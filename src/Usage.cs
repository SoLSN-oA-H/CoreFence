using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CoreFence
{
    // 論理プロセッサごとの使用率を、Windows の集計（NtQuerySystemInformation）から読む。
    // パフォーマンスカウンターと違い、Windows の表示言語に左右されない
    public static class CpuLoad
    {
        [DllImport("ntdll.dll")]
        static extern int NtQuerySystemInformation(int cls, IntPtr info, int length, out int returned);
        const int SystemProcessorPerformanceInformation = 8;
        const int EntrySize = 48;   // Idle, Kernel, User, Dpc, Interrupt（各 8 バイト）＋ InterruptCount

        static long[] lastIdle, lastTotal;

        // 前回呼んだときからの使用率（0〜1）。初回はすべて 0
        public static double[] Read()
        {
            int n = Cpu.Logical;
            var res = new double[n];
            IntPtr buf = Marshal.AllocHGlobal(EntrySize * 64);
            try
            {
                if (NtQuerySystemInformation(SystemProcessorPerformanceInformation, buf, EntrySize * 64, out int got) != 0) return res;
                int count = Math.Min(n, got / EntrySize);
                var idle = new long[n]; var total = new long[n];
                for (int i = 0; i < count; i++)
                {
                    idle[i] = Marshal.ReadInt64(buf, i * EntrySize);
                    long kernel = Marshal.ReadInt64(buf, i * EntrySize + 8);   // カーネル時間はアイドル時間を含む
                    long user = Marshal.ReadInt64(buf, i * EntrySize + 16);
                    total[i] = kernel + user;
                }
                if (lastIdle != null)
                    for (int i = 0; i < count; i++)
                    {
                        long dt = total[i] - lastTotal[i], di = idle[i] - lastIdle[i];
                        res[i] = dt <= 0 ? 0 : Math.Max(0, Math.Min(1, 1 - (double)di / dt));
                    }
                lastIdle = idle; lastTotal = total;
            }
            catch { }
            finally { Marshal.FreeHGlobal(buf); }
            return res;
        }
    }

    // スレッドごとの使用率の棒グラフ。物理コアごとにまとめ、予約中のスレッドはオレンジで描く
    public class UsageView : Control
    {
        double[] load = new double[Cpu.Logical];
        long reserved;
        public static readonly Color Reserve = Color.FromArgb(0xFF, 0x8A, 0x1F);

        public UsageView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void Update(double[] l, long reservedMask)
        {
            load = l; reserved = reservedMask;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Th.Box);
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            int cores = Cpu.Cores.Count;
            float groupW = (Width - 8f) / cores;
            int labelH = TextRenderer.MeasureText("0", Font).Height;
            int top = labelH + 4, bottom = Height - labelH - 6;
            Color bar = Th.Dark ? Color.FromArgb(80, 160, 255) : Color.FromArgb(30, 110, 220);
            using (var line = new Pen(Th.Line))
            using (var back = new SolidBrush(Th.Dark ? Color.FromArgb(60, 60, 60) : Color.FromArgb(232, 232, 232)))
            {
                for (int c = 0; c < cores; c++)
                {
                    var bits = Cpu.Bits(Cpu.Cores[c]);
                    float gx = 4 + c * groupW;
                    float bw = Math.Min(28, (groupW - 10) / Math.Max(1, bits.Count) - 4);
                    float startX = gx + (groupW - (bw + 4) * bits.Count + 4) / 2;
                    for (int t = 0; t < bits.Count; t++)
                    {
                        int lp = bits[t];
                        double v = lp < load.Length ? load[lp] : 0;
                        bool res = (reserved & (1L << lp)) != 0;
                        var r = new RectangleF(startX + t * (bw + 4), top, bw, bottom - top);
                        g.FillRectangle(back, r);
                        float h = (float)(r.Height * v);
                        using (var fill = new SolidBrush(res ? Reserve : bar)) g.FillRectangle(fill, r.X, r.Bottom - h, r.Width, h);
                        if (res) using (var pen = new Pen(Reserve, 2)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                        TextRenderer.DrawText(g, ((int)Math.Round(v * 100)).ToString(), Font, new Rectangle((int)r.X - 6, 1, (int)r.Width + 12, labelH), res ? Reserve : Th.Fore, flags);
                    }
                    TextRenderer.DrawText(g, L.F("コア{0}", c), Font, new Rectangle((int)gx, bottom + 3, (int)groupW, labelH), Th.Dim, flags);
                    if (c > 0) g.DrawLine(line, gx, top, gx, bottom);
                }
            }
        }
    }
}
