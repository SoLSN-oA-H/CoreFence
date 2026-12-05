using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace CoreFence
{
    // ================================================================ CPU の情報
    public static class Cpu
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetLogicalProcessorInformation(IntPtr buffer, ref uint length);

        // 64 スレッドを超える CPU（プロセッサグループが複数）は、最初の 64 スレッドだけ扱う
        public static readonly int Logical = Math.Min(Environment.ProcessorCount, 64);
        public static readonly long Sys = Logical >= 64 ? -1L : (1L << Logical) - 1;
        public static readonly List<long> Cores = LoadCores();

        // 物理コアごとの論理プロセッサのマスク（SMT の組を Windows から読む）
        static List<long> LoadCores()
        {
            var list = new List<long>();
            try
            {
                uint len = 0;
                GetLogicalProcessorInformation(IntPtr.Zero, ref len);
                IntPtr buf = Marshal.AllocHGlobal((int)len);
                try
                {
                    if (GetLogicalProcessorInformation(buf, ref len))
                    {
                        int size = IntPtr.Size == 8 ? 32 : 24;
                        for (int off = 0; off + size <= len; off += size)
                        {
                            long mask = IntPtr.Size == 8 ? Marshal.ReadInt64(buf, off) : Marshal.ReadInt32(buf, off);
                            int rel = Marshal.ReadInt32(buf, off + IntPtr.Size);
                            if (rel == 0 && (mask & Sys) != 0) list.Add(mask & Sys);   // RelationProcessorCore
                        }
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch { }
            if (list.Count == 0) for (int i = 0; i < Logical; i++) list.Add(1L << i);
            list.Sort((a, b) => LowBit(a).CompareTo(LowBit(b)));
            return list;
        }

        public static int LowBit(long m) { for (int i = 0; i < 64; i++) if ((m & (1L << i)) != 0) return i; return 64; }

        public static List<int> Bits(long m)
        {
            var r = new List<int>();
            for (int i = 0; i < 64; i++) if ((m & (1L << i)) != 0) r.Add(i);
            return r;
        }

        // 各コアの n 番目のスレッドだけ
        public static long NthThread(int n)
        {
            long m = 0;
            foreach (var c in Cores) { var b = Bits(c); if (b.Count > n) m |= 1L << b[n]; }
            return m;
        }

        public static string Describe(long m) =>
            m == 0 ? L.T("なし") : string.Join(",", Bits(m)) + " (" + m.ToString("X") + ")";
    }

    // ================================================================ 設定
    public class Rule
    {
        public string Name = "";
        public bool Enabled = true;
        public bool SetAffinity = true;
        public int Method;   // 0 = アフィニティ（拒否されたら CPU Sets）、1 = CPU Sets だけ
        public long Mask;          // このアプリを動かすスレッド
        public bool Reserve;
        public long ReserveMask;   // 予約するスレッド（動かすスレッドとは別に選べる）
        public int Priority;   // Prio の番号
        public int Instance;   // 0 = すべての起動、n = 起動中のうち古い順で n 個目だけ（複数起動用）
        public const int MaxInstance = 4;
        public static string InstanceLabel(int n) => n <= 0 ? L.T("すべての起動") : L.F("{0}個目の起動", n);
        public string Title => (Name.Length == 0 ? L.T("(名前なし)") : Name) + (Instance > 0 ? " (" + InstanceLabel(Instance) + ")" : "");
        public override string ToString() => Title + (Reserve ? "  [" + L.T("予約") + "]" : "");
    }

    public static class Prio
    {
        public static readonly string[] Labels = { "変更しない", "高", "通常以上", "通常", "通常以下", "低" };
        public static readonly ProcessPriorityClass[] Values = {
            ProcessPriorityClass.Normal, ProcessPriorityClass.High, ProcessPriorityClass.AboveNormal,
            ProcessPriorityClass.Normal, ProcessPriorityClass.BelowNormal, ProcessPriorityClass.Idle };
    }

    public class Settings
    {
        public List<Rule> Rules = new List<Rule>();
        public string ExcludeText = "start_protected_game, EasyAntiCheat, EasyAntiCheat_EOS, BEService, vgc, explorer, steam, VirtualDesktop.Streamer, VirtualDesktop.Service, vrserver, vrcompositor, vrmonitor, vrdashboard, vrstartup, OVRServer_x64, audiodg, dwm, csrss, smss, wininit, winlogon, services, lsass, System, Idle, Registry, Memory Compression, Secure System";
        public int IntervalSec = 2;
        public string Lang;   // null = 初回（Windows の表示言語から選ぶ）
        public string Theme = "";
        public HashSet<string> Exclude = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string LoadError;   // 設定ファイルを読めなかったときの理由（そのときは保存しない）

        public static string StripExe(string s)
        {
            s = (s ?? "").Trim();
            return s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - 4).Trim() : s;
        }

        public void ParseExclude()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in ExcludeText.Split(new[] { ',', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var n = StripExe(p);
                if (n.Length > 0) set.Add(n);
            }
            Exclude = set;
        }

        public static Settings Load(string path)
        {
            var s = new Settings();
            if (!File.Exists(path)) { s.ParseExclude(); return s; }
            string[] lines;
            try { lines = File.ReadAllLines(path, Encoding.UTF8); }
            catch (Exception ex)
            {
                // 読めない（ほかのソフトが開いている等）ときは、既定の設定で動く。元の設定を上書きしないよう、保存もしない
                s.LoadError = ex.Message;
                s.ParseExclude();
                return s;
            }
            Rule cur = null;
            int ver = 1;
            bool sawExclude = false;
            var hasResMask = new HashSet<Rule>();   // ReserveMask を読めたルール（64 スレッドの CPU では -1 も正しい値なので、印に使えない）
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                if (line.Equals("[Rule]", StringComparison.OrdinalIgnoreCase)) { cur = new Rule(); s.Rules.Add(cur); continue; }
                if (line.StartsWith("[")) { cur = null; continue; }
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                var k = line.Substring(0, eq).Trim().ToLowerInvariant();
                var v = line.Substring(eq + 1).Trim();
                try
                {
                    if (cur == null)
                    {
                        if (k == "exclude") { s.ExcludeText = v; sawExclude = true; }
                        else if (k == "version") ver = int.Parse(v);
                        else if (k == "intervalsec") s.IntervalSec = Math.Max(1, Math.Min(60, int.Parse(v)));
                        else if (k == "lang") s.Lang = v;
                        else if (k == "theme") s.Theme = v;
                    }
                    else
                    {
                        if (k == "name") cur.Name = StripExe(v);
                        else if (k == "enabled") cur.Enabled = bool.Parse(v);
                        else if (k == "setaffinity") cur.SetAffinity = bool.Parse(v);
                        else if (k == "method") cur.Method = v == "1" ? 1 : 0;
                        else if (k == "mask") cur.Mask = Convert.ToInt64(v, 16) & Cpu.Sys;
                        else if (k == "reserve") cur.Reserve = bool.Parse(v);
                        else if (k == "reservemask") { cur.ReserveMask = Convert.ToInt64(v, 16) & Cpu.Sys; hasResMask.Add(cur); }
                        else if (k == "instance") cur.Instance = Math.Max(0, Math.Min(Rule.MaxInstance, int.Parse(v)));
                        else if (k == "priority") cur.Priority = Math.Max(0, Math.Min(Prio.Labels.Length - 1, int.Parse(v)));
                    }
                }
                catch { }
            }
            // 1.0.0 の設定ファイルには ReserveMask が無い（動かすスレッドと同じスレッドを予約していた）
            foreach (var r in s.Rules) if (!hasResMask.Contains(r)) r.ReserveMask = r.Mask;
            // 古い設定（Version 2 より前）には、ゲームの起動元（エクスプローラー・Steam）を 1 回だけ足す
            // （予約で外すと、そこから起動したゲームが制限を受け継ぐため）
            if (ver < 2 && sawExclude)
            {
                s.ParseExclude();
                foreach (var n in new[] { "explorer", "steam" })
                    if (!s.Exclude.Contains(n)) { string t = s.ExcludeText.Trim().TrimEnd(','); s.ExcludeText = t.Length == 0 ? n : t + ", " + n; }
            }
            s.ParseExclude();
            return s;
        }

        public void Save(string path)
        {
            if (LoadError != null) return;
            var sb = new StringBuilder();
            sb.AppendLine("# CoreFence settings (saved automatically by the app)");
            sb.AppendLine("[General]");
            sb.AppendLine("Version=2");
            sb.AppendLine("Lang=" + (Lang ?? ""));
            sb.AppendLine("Theme=" + Theme);
            sb.AppendLine("IntervalSec=" + IntervalSec);
            sb.AppendLine("Exclude=" + ExcludeText.Replace("\r", " ").Replace("\n", " "));
            foreach (var r in Rules)
            {
                sb.AppendLine();
                sb.AppendLine("[Rule]");
                sb.AppendLine("Name=" + r.Name);
                sb.AppendLine("Enabled=" + r.Enabled);
                sb.AppendLine("SetAffinity=" + r.SetAffinity);
                sb.AppendLine("Method=" + r.Method);
                sb.AppendLine("Mask=" + r.Mask.ToString("X"));
                sb.AppendLine("Reserve=" + r.Reserve);
                sb.AppendLine("ReserveMask=" + r.ReserveMask.ToString("X"));
                sb.AppendLine("Priority=" + r.Priority);
                sb.AppendLine("Instance=" + r.Instance);
            }
            // 書きかけで止まっても壊れないよう、別のファイルに書いてから置き換える
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(true));
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
    }

    // ================================================================ 本体の処理
    public class Engine
    {
        class Moved { public string Name; public long Orig; public long Restore; public long Reserved; }

        public Settings S;
        public bool Paused;
        public HashSet<int> OnlyPids;   // テスト・画面撮影用：指定した PID だけ扱う
        public string StatusText = "";
        public long Reserved;
        public string StatePath;   // 予約中のスレッドを残すファイル（強制終了からの復旧用）
        public static readonly bool IsAdminReal = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        public static bool ShowAsAdmin;   // 画面撮影用
        public static bool IsAdmin => IsAdminReal || ShowAsAdmin;

        readonly int selfPid = Process.GetCurrentProcess().Id;
        readonly Dictionary<int, Moved> moved = new Dictionary<int, Moved>();
        readonly Dictionary<int, string> applied = new Dictionary<int, string>();
        readonly Dictionary<int, string> ruleErr = new Dictionary<int, string>();
        readonly Dictionary<int, string> failed = new Dictionary<int, string>();
        readonly HashSet<int> widened = new HashSet<int>();
        readonly HashSet<int> cpuSetPids = new HashSet<int>();   // CPU Sets を付けたルールのアプリ
        readonly HashSet<int> affPids = new HashSet<int>();      // アフィニティを付けたルールのアプリ
        DateTime reserveStart;

        static string NameOf(Process p) { try { return p.ProcessName; } catch { return ""; } }

        // 起動した時刻（複数起動の順番を決めるため）。弱い権限で読み、読めなければ初めて見た時刻
        readonly Dictionary<int, long> firstSeen = new Dictionary<int, long>();
        long StartOf(Process p)
        {
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, p.Id);
            if (h != IntPtr.Zero)
            {
                try { if (GetProcessTimes(h, out long c, out _, out _, out _)) return c; }
                finally { CloseHandle(h); }
            }
            if (!firstSeen.TryGetValue(p.Id, out long t)) firstSeen[p.Id] = t = DateTime.UtcNow.ToFileTimeUtc();
            return t;
        }
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetProcessTimes(IntPtr h, out long creation, out long exit, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);

        public void Tick()
        {
            Process[] procs = Process.GetProcesses();
            try
            {
                // 同じ名前に複数のルールを置ける（「1 個目の起動」「2 個目の起動」など）。同じ対象が重なったら一覧の上にあるものが優先
                var rules = new Dictionary<string, List<Rule>>(StringComparer.OrdinalIgnoreCase);
                foreach (var r in S.Rules)
                    if (r.Enabled && r.Name.Length > 0)
                    {
                        if (!rules.TryGetValue(r.Name, out var list)) rules[r.Name] = list = new List<Rule>();
                        list.Add(r);
                    }
                // ルールのあるアプリは、起動中のうち古い順に番号を付ける（1 個目、2 個目…）
                var order = new Dictionary<int, int>();
                foreach (var g in procs.Where(x => OnlyPids == null || OnlyPids.Contains(x.Id))
                                       .Select(x => new { P = x, N = NameOf(x) })
                                       .Where(x => rules.ContainsKey(x.N))
                                       .GroupBy(x => x.N, StringComparer.OrdinalIgnoreCase))
                {
                    int n = 0;
                    foreach (var x in g.OrderBy(x => StartOf(x.P)).ThenBy(x => x.P.Id)) order[x.P.Id] = ++n;
                }
                var ruleApps = new HashSet<int>();

                var alive = new HashSet<int>();
                var running = new Dictionary<Rule, int>();
                var warn = new List<string>();
                long reserved = 0;
                // 予約で外されたプロセスから起動されると、子も同じ制限（全スレッド − 予約）を受け継ぐ。その形かどうかを見分ける
                var resMasks = new HashSet<long> { Reserved & Cpu.Sys };
                long resUnion = 0;
                foreach (var r in rules.Values.SelectMany(x => x)) if (r.Reserve) { resMasks.Add(r.ReserveMask & Cpu.Sys); resUnion |= r.ReserveMask & Cpu.Sys; }
                resMasks.Add(resUnion);
                resMasks.Remove(0); resMasks.Remove(Cpu.Sys);
                bool Inherited(long a) => resMasks.Any(m => a == (Cpu.Sys & ~m));

                // 1) ルールのアプリ：アフィニティと優先度を付ける
                foreach (var p in procs)
                {
                    int pid = p.Id;
                    alive.Add(pid);
                    if (OnlyPids != null && !OnlyPids.Contains(pid)) continue;
                    string name = NameOf(p);
                    // 当てはまるルールがない起動（ルールを無効にした・消した・名前を変えた、「1 個目」だけのルールで 2 個目など）は、
                    // ほかのアプリと同じに扱う。前に付けた指定は外す（外さないと、ルールが無いのに制限が残り、予約が終わってもその制限に「戻される」）
                    void Release()
                    {
                        if (cpuSetPids.Remove(pid)) { try { CpuSets.Clear(pid); } catch { } }
                        if (affPids.Remove(pid)) { try { p.ProcessorAffinity = new IntPtr(Cpu.Sys); } catch { } }
                        applied.Remove(pid); ruleErr.Remove(pid);
                    }
                    if (!rules.TryGetValue(name, out var list)) { if (applied.ContainsKey(pid)) Release(); continue; }
                    order.TryGetValue(pid, out int nth);
                    // 番号を指定したルールを優先し、なければ「すべての起動」のルール
                    var r = list.FirstOrDefault(x => x.Instance == nth) ?? list.FirstOrDefault(x => x.Instance == 0);
                    if (r == null) { Release(); continue; }
                    ruleApps.Add(pid);
                    running.TryGetValue(r, out int c); running[r] = c + 1;
                    if (Paused) continue;
                    if (r.Reserve) reserved |= r.ReserveMask & Cpu.Sys;
                    // 予約で外していたプロセスがルールのアプリになったら（起動の順番が変わったときなど）、元に戻してから扱う
                    if (moved.TryGetValue(pid, out var mv)) { try { p.ProcessorAffinity = new IntPtr(mv.Restore); } catch { } moved.Remove(pid); }
                    if (r.Reserve && !r.SetAffinity && (r.ReserveMask & Cpu.Sys) != 0)
                    {
                        // アフィニティを外から付けないルールは、アプリ自身の設定と予約がずれていないか知らせる
                        try
                        {
                            long a = p.ProcessorAffinity.ToInt64();
                            // 予約の外のスレッドを使っているときだけ知らせる（同じコアのもう片方まで予約して空けておくのは正しい使い方）
                            if ((a & ~(r.ReserveMask & Cpu.Sys)) != 0 && !Inherited(a)) warn.Add(L.F("{0}: 実際に使っているスレッド {1} が予約 {2} と違います", r.Title, Cpu.Describe(a), Cpu.Describe(r.ReserveMask & Cpu.Sys)));
                        }
                        catch { }
                    }

                    string key = name + "|" + (r.SetAffinity ? r.Mask.ToString("X") + "/" + r.Method : "-") + "|" + r.Priority;
                    if (applied.TryGetValue(pid, out var prev) && prev == key) continue;
                    string err = null;
                    string info = null;
                    // 予約中に、予約で外されたプロセスから起動されて制限を受け継いでいたら、全スレッドに戻す
                    // （アンチチートで戻せないときは、起動し直してもらうしかない）
                    string inheritErr = null;
                    try
                    {
                        long a0 = p.ProcessorAffinity.ToInt64();
                        if (Inherited(a0))
                        {
                            try { p.ProcessorAffinity = new IntPtr(Cpu.Sys); info = L.T("予約中に起動されて受け継いだスレッドの制限を外しました"); }
                            catch { inheritErr = L.F("予約中に、予約で移動したアプリから起動されたため、ほかのアプリ用の制限（{0}）を受け継いでいます。予約が「なし」の間に起動し直すか、起動元のアプリを「予約で移動させないプロセス」に入れてください", Cpu.Describe(a0)); }
                        }
                    }
                    catch { }
                    // CPU Sets を付けたあと、アフィニティが別に指定されていないか確かめる（食い違うとアフィニティが優先され、CPU Sets が効かない）
                    void ApplyCpuSets(long m)
                    {
                        CpuSets.Set(pid, m);
                        cpuSetPids.Add(pid);
                        info = L.T("CPU Sets で設定しました");
                        // アンチチートはアフィニティの読み取りも拒否することがある。読めなくても CPU Sets は付いているので、失敗にはしない
                        long a;
                        try { a = p.ProcessorAffinity.ToInt64(); } catch { return; }
                        if ((m & ~a) != 0) err = inheritErr ?? L.F("起動オプションなどでスレッドが {0} に決められているため、CPU Sets が効きません（起動オプションの --affinity を消してください）", Cpu.Describe(a));
                    }
                    if (r.SetAffinity && (r.Mask & Cpu.Sys) != 0)
                    {
                        long mask = r.Mask & Cpu.Sys;
                        if (r.Method == 1)
                        {
                            // CPU Sets（弱い指定）だけを使う。前にアフィニティを付けていたら、先に全スレッドに戻す（残っていると CPU Sets より優先されるため）
                            if (affPids.Remove(pid)) { try { p.ProcessorAffinity = new IntPtr(Cpu.Sys); } catch { } }
                            try { ApplyCpuSets(mask); }
                            catch (Exception ex) { err = L.F("CPU Sets を設定できません（{0}）", ex.Message); }
                        }
                        else
                        {
                            // 前に CPU Sets を付けていたら外してから、アフィニティ（強い指定）を付ける
                            if (cpuSetPids.Remove(pid)) { try { CpuSets.Clear(pid); } catch { } }
                            try { p.ProcessorAffinity = new IntPtr(mask); affPids.Add(pid); }
                            catch (Exception ex)
                            {
                                // アンチチートはアフィニティの変更を拒否することがあるので、弱い権限で付けられる CPU Sets で付け直す
                                try { ApplyCpuSets(mask); }
                                catch (Exception ex2) { err = L.F("アフィニティを変更できません（{0}）", ex.Message) + " / CPU Sets: " + ex2.Message; }
                            }
                        }
                    }
                    else
                    {
                        // スレッドの指定をやめたら、付けていた CPU Sets とアフィニティも外す
                        if (cpuSetPids.Remove(pid)) { try { CpuSets.Clear(pid); } catch { } }
                        if (affPids.Remove(pid)) { try { p.ProcessorAffinity = new IntPtr(Cpu.Sys); } catch { } }
                        if (inheritErr != null) err = inheritErr;
                    }
                    if (r.Priority > 0)
                    {
                        try { p.PriorityClass = Prio.Values[r.Priority]; }
                        catch (Exception ex) { err = (err == null ? "" : err + " ") + L.F("優先度を変更できません（{0}）", ex.Message); }
                    }
                    applied[pid] = key;
                    if (err != null) ruleErr[pid] = "！" + r.Title + ": " + err;
                    else if (info != null) ruleErr[pid] = "・" + r.Title + ": " + info;
                    else ruleErr.Remove(pid);
                }

                // 2) 予約：ほかのプロセスを予約したスレッドから外す
                if (reserved == 0) RestoreAll();
                else
                {
                    if (Reserved == 0) reserveStart = DateTime.Now.AddSeconds(-1);
                    // 強制終了されても次の起動で戻せるよう、予約中のスレッドをファイルに残す
                    if (Reserved != reserved && StatePath != null) { try { File.WriteAllText(StatePath, reserved.ToString("X")); } catch { } }
                    foreach (var p in procs)
                    {
                        int pid = p.Id;
                        if (pid <= 4 || pid == selfPid) continue;
                        if (OnlyPids != null && !OnlyPids.Contains(pid)) continue;
                        string name = NameOf(p);
                        if (name.Length == 0 || ruleApps.Contains(pid)) continue;
                        if (S.Exclude.Contains(name))
                        {
                            // 予約中に「移動させないプロセス」に足されたら、外していたスレッドをすぐ戻す（予約が終わるまで待たない）
                            if (moved.TryGetValue(pid, out var em))
                            {
                                if (em.Name == name) { try { p.ProcessorAffinity = new IntPtr(em.Restore); } catch { } }
                                moved.Remove(pid);
                                widened.Add(pid);
                                continue;
                            }
                            // 除外したプロセスでも、予約中に移動済みの親から起動されると制限を受け継ぐので、全スレッドに戻す（1 回だけ）
                            if (!widened.Add(pid)) continue;
                            try
                            {
                                if (p.StartTime >= reserveStart)
                                {
                                    long a = p.ProcessorAffinity.ToInt64();
                                    if ((a & reserved) == 0 && a != Cpu.Sys) p.ProcessorAffinity = new IntPtr(Cpu.Sys);
                                }
                            }
                            catch { }
                            continue;
                        }

                        bool known = moved.TryGetValue(pid, out var m) && m.Name == name;
                        if (!known && failed.TryGetValue(pid, out var f) && f == name) continue;
                        try
                        {
                            long cur = p.ProcessorAffinity.ToInt64();
                            // 移動済みでも、アプリが自分でアフィニティを戻すことがある（ベンチマークソフトなど）ので、毎回確かめて外し直す
                            if (known && m.Reserved == reserved && (cur & reserved) == 0) continue;
                            if (!known)
                            {
                                // 予約中に起動したプロセスは、親から制限済みのアフィニティを受け継いでいるので、戻すときは全スレッドにする
                                bool startedDuring = false;
                                try { startedDuring = p.StartTime >= reserveStart; } catch { }
                                // 受け継いだ制限を「元のアフィニティ」にすると、予約するスレッドが減っても（予約のルールが 1 つ終わったなど）、空いたスレッドに戻れない
                                bool inherited = startedDuring && Inherited(cur);
                                m = new Moved { Name = name, Orig = inherited ? Cpu.Sys : cur, Restore = startedDuring ? Cpu.Sys : cur };
                            }
                            long target = m.Orig & ~reserved;
                            if (target == 0) target = Cpu.Sys & ~reserved;
                            if (target == 0) continue;
                            if (cur != target) p.ProcessorAffinity = new IntPtr(target);
                            m.Reserved = reserved;
                            moved[pid] = m;
                        }
                        catch { failed[pid] = name; }
                    }
                }
                Reserved = reserved;

                foreach (var k in moved.Keys.Where(x => !alive.Contains(x)).ToList()) moved.Remove(k);
                foreach (var k in applied.Keys.Where(x => !alive.Contains(x)).ToList()) applied.Remove(k);
                foreach (var k in ruleErr.Keys.Where(x => !alive.Contains(x)).ToList()) ruleErr.Remove(k);
                foreach (var k in failed.Keys.Where(x => !alive.Contains(x)).ToList()) failed.Remove(k);
                widened.RemoveWhere(x => !alive.Contains(x));
                foreach (var k in firstSeen.Keys.Where(x => !alive.Contains(x)).ToList()) firstSeen.Remove(k);
                cpuSetPids.RemoveWhere(x => !alive.Contains(x));
                affPids.RemoveWhere(x => !alive.Contains(x));

                var sb = new StringBuilder();
                sb.AppendLine((Paused ? L.T("一時停止中（予約は解除済み）") : L.T("動作中")) + (IsAdmin ? "" : "　" + L.T("※管理者権限なし：多くのプロセスを変更できません")));
                if (S.LoadError != null) sb.AppendLine("！" + L.F("設定ファイルを読めませんでした（{0}）。変更は保存されません", S.LoadError));
                if (!S.Rules.Any(x => x.Enabled && x.Name.Length > 0)) sb.AppendLine(L.T("左の「追加」でルールを作ってください"));
                foreach (var r in S.Rules.Where(x => x.Enabled && x.Name.Length > 0))
                {
                    running.TryGetValue(r, out int c);
                    sb.AppendLine("・" + r.Title + ": " + (c > 0 ? L.T("起動中") + (c > 1 ? " (" + c + ")" : "") : L.T("停止中")));
                    if (r.Reserve && (r.ReserveMask & Cpu.Sys) == 0) sb.AppendLine("！" + L.F("{0}: 予約するスレッドが選ばれていません", r.Title));
                }
                sb.AppendLine(L.F("予約中のスレッド：{0}", Cpu.Describe(Reserved)));
                if (Reserved != 0) sb.AppendLine(L.F("予約のため移動したプロセス：{0}　移動できなかったプロセス：{1}（主に OS の保護プロセス）", moved.Count, failed.Count));
                foreach (var e in ruleErr.Values.Concat(warn.Select(w => "！" + w)).Distinct()) sb.AppendLine(e);
                StatusText = sb.ToString().TrimEnd();
            }
            finally { foreach (var p in procs) p.Dispose(); }
        }

        // 予約で動かしたプロセスを元に戻す
        public void RestoreAll()
        {
            if (Reserved == 0 && moved.Count == 0) return;
            long wasReserved = Reserved;
            foreach (var kv in moved)
            {
                try
                {
                    using (var p = Process.GetProcessById(kv.Key))
                    {
                        if (NameOf(p) != kv.Value.Name) continue;
                        if (p.ProcessorAffinity.ToInt64() != kv.Value.Restore) p.ProcessorAffinity = new IntPtr(kv.Value.Restore);
                    }
                }
                catch { }
            }
            // 最後の確認のあとに、外した親から起動されて制限を受け継いだプロセスも戻す（まだ moved に入っていない）
            if (wasReserved != 0) Sweep(wasReserved, reserveStart);
            moved.Clear();
            failed.Clear();
            widened.Clear();
            Reserved = 0;
            if (StatePath != null) { try { File.Delete(StatePath); } catch { } }
        }

        // アフィニティがちょうど「予約したスレッドを除いた全部」になっているプロセスを、全スレッドに戻す
        static void Sweep(long reservedMask, DateTime? since)
        {
            long restricted = Cpu.Sys & ~reservedMask;
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (since.HasValue && p.StartTime < since.Value) continue;
                    if (p.ProcessorAffinity.ToInt64() == restricted) p.ProcessorAffinity = new IntPtr(Cpu.Sys);
                }
                catch { }
                finally { p.Dispose(); }
            }
        }

        // 前回、予約したまま強制終了された（ファイルが残っている）なら、外したままのプロセスを戻す
        public void RecoverAfterCrash()
        {
            if (StatePath == null || !File.Exists(StatePath)) return;
            try { Sweep(Convert.ToInt64(File.ReadAllText(StatePath).Trim(), 16), null); } catch { }
            try { File.Delete(StatePath); } catch { }
        }
    }

    // ================================================================ 自動起動（タスクスケジューラ）
    public static class AutoStart
    {
        const string Task = "CoreFence";

        // 自動起動で動かす exe の置き場所。管理者しか書き換えられない Program Files の中にする。
        // ユーザーが書き込めるフォルダの exe をそのまま登録すると、権限のないプログラムが exe（や同じフォルダの .config・DLL）を
        // 差し替えるだけで、次のログオン時に管理者権限で、確認なしに動けてしまうため
        public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "CoreFence");
        public static string InstallExe => Path.Combine(InstallDir, "CoreFence.exe");
        public static bool RunningFromInstall => string.Equals(Path.GetFullPath(Application.ExecutablePath), Path.GetFullPath(InstallExe), StringComparison.OrdinalIgnoreCase);

        // タスクスケジューラを COM で直接使う（XML を一時ファイルに書かないので、途中ですり替えられない）
        static dynamic Root()
        {
            dynamic svc = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service"));
            svc.Connect();
            return svc.GetFolder("\\");
        }

        public static bool IsOn()
        {
            try { Root().GetTask(Task); return true; } catch { return false; }
        }

        // 登録されている exe のパス（無ければ null）
        public static string RegisteredPath()
        {
            try { return (string)Root().GetTask(Task).Definition.Actions.Item(1).Path; } catch { return null; }
        }

        // 成功なら null、失敗なら理由。オンにするときは exe と設定を Program Files にコピーして、そちらを登録する
        public static string Set(bool on)
        {
            if (!on)
            {
                try { Root().DeleteTask(Task, 0); return null; }
                catch { return IsOn() ? L.T("解除できませんでした（管理者権限が必要です）") : null; }
            }
            string exe;
            try { exe = Install(); }
            catch (Exception ex) { return L.F("Program Files にコピーできませんでした（{0}）", ex.Message); }
            return Register(exe);
        }

        // 今の exe と設定を Program Files\CoreFence にコピーする（すでにそこで動いているなら何もしない）
        static string Install()
        {
            if (RunningFromInstall) return InstallExe;
            Directory.CreateDirectory(InstallDir);
            File.Copy(Application.ExecutablePath, InstallExe, true);
            string ini = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "CoreFence.ini");
            if (File.Exists(ini)) File.Copy(ini, Path.Combine(InstallDir, "CoreFence.ini"), true);
            return InstallExe;
        }

        // Program Files で動いているときだけ、登録先がずれていたら直す
        public static void Refresh()
        {
            if (!RunningFromInstall || !IsOn()) return;
            if (!string.Equals(RegisteredPath(), InstallExe, StringComparison.OrdinalIgnoreCase)) Register(InstallExe);
        }

        static string Register(string exe)
        {
            string user = WindowsIdentity.GetCurrent().Name;
            string xml =
"<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
"<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
"  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + Esc(user) + "</UserId></LogonTrigger></Triggers>\r\n" +
"  <Principals><Principal id=\"Author\"><UserId>" + Esc(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
"  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>6</Priority></Settings>\r\n" +
"  <Actions Context=\"Author\"><Exec><Command>" + Esc(exe) + "</Command><Arguments>--tray</Arguments></Exec></Actions>\r\n" +
"</Task>\r\n";
            try { Root().RegisterTask(Task, xml, 6 /* 作成または更新 */, null, null, 3 /* 対話ログオンのトークン */, null); return null; }
            catch (Exception ex) { return L.F("登録できませんでした（{0}）", ex.Message); }
        }

        static string Esc(string s) => System.Security.SecurityElement.Escape(s);
    }

    // 作者への支援（寄付）のページ。空ならボタンを出さない
    public static class Donate
    {
        public const string GitHubSponsors = "";   // 承認されたら：https://github.com/sponsors/SoLSN-oA-H
        public const string KoFi = "https://ko-fi.com/SoL5noAH";
        public const string Afdian = "https://afdian.com/a/SoL5noAH";
        public static bool Any => All.Length > 0;
        public static string[] All => new[] { GitHubSponsors, KoFi, Afdian }.Where(IsSafe).ToArray();
        // https の決まったサイトだけ開く（ほかのものを開かないように）
        public static bool IsSafe(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" &&
            ((u.Host == "github.com" && u.AbsolutePath.StartsWith("/sponsors/")) || u.Host == "ko-fi.com" || u.Host == "afdian.com" || u.Host == "www.afdian.com" || u.Host == "afdian.net" || u.Host == "ifdian.net");
        public static void Open(string url)
        {
            if (!IsSafe(url)) return;
            // 管理者権限のまま開くと、ブラウザまで管理者権限で動き、関連付け（ユーザーが書き換えられる）経由で任意のコマンドも動き得る。
            // explorer.exe に渡すと、普通の権限で動いているデスクトップのシェルが開くので、権限が下がる
            try { Process.Start(new ProcessStartInfo(SysExe.Explorer, "\"" + url + "\"") { UseShellExecute = false }); } catch { }
        }
    }

    // CPU Sets：アフィニティより弱い「このスレッドで動いてほしい」という指定。
    // 付けるのに必要な権限が PROCESS_SET_LIMITED_INFORMATION だけなので、アフィニティを拒否するアプリにも付けられることがある
    public static class CpuSets
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetSystemCpuSetInformation(IntPtr info, uint length, out uint returned, IntPtr process, uint flags);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetProcessDefaultCpuSets(IntPtr process, uint[] ids, uint count);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetProcessDefaultCpuSets(IntPtr process, uint[] ids, uint count, out uint required);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);
        const uint PROCESS_SET_LIMITED_INFORMATION = 0x2000, PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        // 論理プロセッサの番号 → CPU Set の ID（プロセッサグループ 0 だけ）
        static readonly Dictionary<int, uint> idOf = Load();

        static Dictionary<int, uint> Load()
        {
            var map = new Dictionary<int, uint>();
            try
            {
                GetSystemCpuSetInformation(IntPtr.Zero, 0, out uint len, IntPtr.Zero, 0);
                if (len == 0) return map;
                IntPtr buf = Marshal.AllocHGlobal((int)len);
                try
                {
                    if (!GetSystemCpuSetInformation(buf, len, out len, IntPtr.Zero, 0)) return map;
                    for (int off = 0; off + 16 <= len;)
                    {
                        int size = Marshal.ReadInt32(buf, off);
                        if (size <= 0) break;
                        int type = Marshal.ReadInt32(buf, off + 4);      // 0 = CpuSetInformation
                        uint id = (uint)Marshal.ReadInt32(buf, off + 8);
                        short group = Marshal.ReadInt16(buf, off + 12);
                        int lp = Marshal.ReadByte(buf, off + 14);
                        if (type == 0 && group == 0 && lp < 64) map[lp] = id;
                        off += size;
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            catch { }
            return map;
        }

        // 付けた CPU Sets を外す（Windows に任せる状態に戻す）
        public static void Clear(int pid)
        {
            IntPtr h = OpenProcess(PROCESS_SET_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try { if (!SetProcessDefaultCpuSets(h, null, 0)) throw new System.ComponentModel.Win32Exception(); }
            finally { CloseHandle(h); }
        }

        public static void Set(int pid, long mask)
        {
            var ids = Cpu.Bits(mask).Where(idOf.ContainsKey).Select(i => idOf[i]).ToArray();
            if (ids.Length == 0) throw new InvalidOperationException("no CPU set IDs");
            IntPtr h = OpenProcess(PROCESS_SET_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try { if (!SetProcessDefaultCpuSets(h, ids, (uint)ids.Length)) throw new System.ComponentModel.Win32Exception(); }
            finally { CloseHandle(h); }
        }

        // 付いている CPU Sets を、論理プロセッサのマスクで返す（無ければ 0）
        public static long Get(int pid)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            try
            {
                var ids = new uint[128];
                if (!GetProcessDefaultCpuSets(h, ids, (uint)ids.Length, out uint n)) throw new System.ComponentModel.Win32Exception();
                long m = 0;
                foreach (var kv in idOf) if (ids.Take((int)n).Contains(kv.Value)) m |= 1L << kv.Key;
                return m;
            }
            finally { CloseHandle(h); }
        }
    }

    // Windows の実行ファイルは、必ずシステムフォルダのものをフルパスで使う。
    // 名前だけで起動すると、exe と同じフォルダに置かれた同名の偽物が、管理者権限で動くおそれがあるため
    public static class SysExe
    {
        public static readonly string Explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
    }
}
