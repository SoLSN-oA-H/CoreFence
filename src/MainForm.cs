using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace CoreFence
{
    public class MainForm : Form
    {
        readonly Engine eng;
        readonly string iniPath;
        bool loading, quitting;
        Rule cur;

        CheckedListBox lstRules;
        ComboBox cmbName, cmbPrio, cboLang, cboTheme;
        CheckBox chkSetAff, chkReserve, chkAuto;
        ComboBox cmbMethod;
        Label lblMethodHint;
        TextBox tbMask, tbExclude, tbStatus;
        Label lblCount, lblEmpty;
        GroupBox grp;
        readonly List<CheckBox> threadBoxes = new List<CheckBox>();
        NotifyIcon tray;
        ToolStripMenuItem miPause;
        readonly System.Windows.Forms.Timer timer, loadTimer;
        UsageView usage;
        readonly Icon appIcon;

        public MainForm(Engine eng, string iniPath)
        {
            this.eng = eng;
            this.iniPath = iniPath;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { appIcon = SystemIcons.Application; }
            Icon = appIcon;
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            tray = new NotifyIcon { Icon = appIcon, Text = "CoreFence", Visible = true };
            tray.DoubleClick += (s, e) => ShowWindow();
            RebuildUi();

            timer = new System.Windows.Forms.Timer { Interval = Math.Max(1, eng.S.IntervalSec) * 1000 };
            timer.Tick += (s, e) => DoTick();
            timer.Start();
            // スレッドの使用率は 1 秒ごと（窓が見えているときだけ描く）
            loadTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            loadTimer.Tick += (s, e) => { var l = CpuLoad.Read(); if (Visible && usage != null) usage.Update(l, eng.Reserved); };
            loadTimer.Start();
            Microsoft.Win32.SystemEvents.SessionEnding += (s, e) => { try { eng.RestoreAll(); } catch { } };
            // 「Windows に合わせる」のときは、Windows 側でライト／ダークを切り替えたら追いかける
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnWindowsThemeChanged;
            DoTick();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Th.TitleBar(this);
        }

        // 画面を作り直す（言語・明るさの切り替えでも使う）
        void RebuildUi()
        {
            int sel = cur == null ? 0 : Math.Max(0, eng.S.Rules.IndexOf(cur));
            SuspendLayout();
            Controls.Clear();
            threadBoxes.Clear();
            Font = new Font(L.FontName, 9f);
            Text = "CoreFence " + Application.ProductVersion + (Engine.IsAdmin ? "" : "  " + L.T("（管理者権限なし）"));
            ClientSize = new Size(860, 880);
            BuildUi();
            Th.Apply(this);
            // 画面が小さい（拡大率が大きい）ときは、画面に収まる高さにしてスクロールできるようにする
            AutoScroll = true;
            var wa = Screen.FromControl(this).WorkingArea;
            // 縦のスクロールバーが出る分だけ横幅を広げる（広げないと右端が隠れて横にもスクロールが出る）
            if (Height > wa.Height) { Height = wa.Height; Width += SystemInformation.VerticalScrollBarWidth; }
            ResumeLayout();
            BuildTrayMenu();
            ReloadList(sel);
            DoTick();
        }

        void BuildUi()
        {
            // ---- 上の行：支援・明るさ・言語（右から並べる）
            var opts = new FlowLayoutPanel { Location = new Point(220, 6), Size = new Size(630, 34), FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            cboLang = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120, Margin = new Padding(3, 4, 0, 3) };
            cboLang.Items.AddRange(L.Names);
            cboLang.SelectedIndex = Math.Max(0, Array.IndexOf(L.Codes, L.Lang));
            cboLang.SelectedIndexChanged += (s, e) => OnLanguageChanged();
            cboTheme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(3, 4, 3, 3) };
            cboTheme.Items.AddRange(new object[] { L.T("Windows に合わせる"), L.T("ライト"), L.T("ダーク") });
            cboTheme.SelectedIndex = Math.Max(0, Array.IndexOf(Th.Modes, Th.Mode));
            cboTheme.Width = cboTheme.Items.Cast<object>().Max(o => TextRenderer.MeasureText(o.ToString(), Font).Width) + SystemInformation.VerticalScrollBarWidth + 12;
            cboTheme.SelectedIndexChanged += (s, e) => OnThemeChanged();
            opts.Controls.Add(cboLang);
            opts.Controls.Add(cboTheme);
            if (Donate.Any)
            {
                // 作者への支援：押すと Ko-fi（カード・PayPal）と 爱发电（支付宝・微信）を選べる。中文のときは 爱发电 を上に
                var btnDonate = new Button { Text = L.T("♥ 開発者を支援"), AutoSize = true, Margin = new Padding(3, 3, 6, 3), ForeColor = Th.Heart };
                var menu = new ContextMenuStrip();
                var kofi = new ToolStripMenuItem(L.T("Ko-fi（クレジットカード・PayPal）"), null, (s, e) => Donate.Open(Donate.KoFi)) { Visible = Donate.IsSafe(Donate.KoFi) };
                var afd = new ToolStripMenuItem(L.T("爱发电（支付宝・微信支付）"), null, (s, e) => Donate.Open(Donate.Afdian)) { Visible = Donate.IsSafe(Donate.Afdian) };
                var gh = new ToolStripMenuItem(L.T("GitHub Sponsors（クレジットカードなど）"), null, (s, e) => Donate.Open(Donate.GitHubSponsors)) { Visible = Donate.IsSafe(Donate.GitHubSponsors) };
                menu.Items.Add(gh);
                if (L.Lang == "zh") menu.Items.AddRange(new ToolStripItem[] { afd, kofi }); else menu.Items.AddRange(new ToolStripItem[] { kofi, afd });
                Th.Apply(menu);
                btnDonate.Click += (s, e) => { if (Donate.All.Length == 1) Donate.Open(Donate.All[0]); else menu.Show(btnDonate, new Point(0, btnDonate.Height)); };
                opts.Controls.Add(btnDonate);
            }
            Controls.Add(opts);

            // ---- 左：ルールの一覧
            int top = 44;
            Controls.Add(new Label { Text = L.T("ルール（チェック＝有効）"), Location = new Point(10, top), AutoSize = true });
            lstRules = new CheckedListBox { Location = new Point(10, top + 22), Size = new Size(200, 330), CheckOnClick = false, IntegralHeight = false };
            lstRules.SelectedIndexChanged += (s, e) => { if (!loading) ShowRule(lstRules.SelectedItem as Rule); };
            lstRules.ItemCheck += (s, e) =>
            {
                if (loading) return;
                ((Rule)lstRules.Items[e.Index]).Enabled = e.NewValue == CheckState.Checked;
                Save();
            };
            var btnAdd = new Button { Text = L.T("追加"), Location = new Point(10, top + 358), Size = new Size(97, 28) };
            btnAdd.Click += (s, e) =>
            {
                eng.S.Rules.Add(new Rule { Name = "", Mask = Cpu.Sys, SetAffinity = true });
                Save(); ReloadList(eng.S.Rules.Count - 1); cmbName.Focus();
            };
            var btnDel = new Button { Text = L.T("削除"), Location = new Point(113, top + 358), Size = new Size(97, 28) };
            btnDel.Click += (s, e) =>
            {
                if (cur == null) return;
                int i = eng.S.Rules.IndexOf(cur);
                eng.S.Rules.Remove(cur); Save(); ReloadList(Math.Min(i, eng.S.Rules.Count - 1));
            };
            Controls.AddRange(new Control[] { lstRules, btnAdd, btnDel });

            // ---- 右：選んだルールの設定
            grp = new GroupBox { Text = L.T("ルールの設定"), Location = new Point(220, top - 4), Size = new Size(630, 414) };
            Controls.Add(grp);
            // ルールが無い・選んでいないときは、枠ごと隠して案内を出す（無効にした部品の文字は、ダークでも黒っぽく描かれて読めないため）
            lblEmpty = new Label { Text = L.T("左の「追加」でルールを作ってください"), Location = new Point(236, top + 20), AutoSize = true, ForeColor = Th.Dim, Visible = false };
            Controls.Add(lblEmpty);
            int y = 22;
            var lblName = new Label { Text = L.T("プロセス名（.exe なし。▼で実行中から選べる）"), Location = new Point(12, y + 4), AutoSize = true };
            grp.Controls.Add(lblName);
            int nameX = Math.Max(300, 12 + TextRenderer.MeasureText(lblName.Text, Font).Width + 10);
            cmbName = new ComboBox { Location = new Point(nameX, y), Size = new Size(615 - nameX, 24), DropDownStyle = ComboBoxStyle.DropDown };
            cmbName.DropDown += (s, e) => FillProcessNames();
            cmbName.TextChanged += (s, e) => { if (loading || cur == null) return; cur.Name = Settings.StripExe(cmbName.Text); Save(); RefreshItem(); };
            grp.Controls.Add(cmbName);

            y += 32;
            chkSetAff = new CheckBox { Text = L.T("このアプリを下のスレッドで動かす"), Location = new Point(12, y), AutoSize = true };
            chkSetAff.CheckedChanged += (s, e) => { if (loading || cur == null) return; cur.SetAffinity = chkSetAff.Checked; Save(); };
            grp.Controls.Add(chkSetAff);
            // 指定の方法：アフィニティ（強い）か CPU Sets（弱い）
            int mx = 12 + TextRenderer.MeasureText(chkSetAff.Text, Font).Width + 30;
            cmbMethod = new ComboBox { Location = new Point(mx, y - 3), Size = new Size(Math.Min(260, 615 - mx), 24), DropDownStyle = ComboBoxStyle.DropDownList };
            cmbMethod.Items.AddRange(new object[] { L.T("アフィニティ（強い指定）"), L.T("CPU Sets（弱い指定）") });
            cmbMethod.SelectedIndexChanged += (s, e) => { UpdateMethodHint(); if (loading || cur == null) return; cur.Method = cmbMethod.SelectedIndex; Save(); };
            grp.Controls.Add(cmbMethod);
            y += 22;
            lblMethodHint = new Label { Location = new Point(30, y), Size = new Size(590, 18), ForeColor = Th.Dim };
            grp.Controls.Add(lblMethodHint);

            // スレッドの選択（物理コアごとに 1 行）
            y += 24;
            int colW = Math.Max(90, threadLabelWidth() + 30);
            int pnlW = 62 + colW * Cpu.Cores.Max(c => Cpu.Bits(c).Count) + 20;
            var pnl = new Panel { Location = new Point(12, y), Size = new Size(pnlW, 210), AutoScroll = true, BorderStyle = BorderStyle.FixedSingle };
            // 列の見出し（1 行＝1 つの物理コア。左の列が各コアの 1 個目、右の列が 2 個目のスレッド）
            int maxT = Cpu.Cores.Max(c => Cpu.Bits(c).Count);
            if (maxT > 1)
                for (int t = 0; t < maxT; t++)
                    pnl.Controls.Add(new Label { Text = L.F("{0}個目", t + 1), Location = new Point(62 + t * colW, 4), AutoSize = true, ForeColor = Th.Dim });
            int ry = maxT > 1 ? 24 : 4;
            for (int ci = 0; ci < Cpu.Cores.Count; ci++)
            {
                pnl.Controls.Add(new Label { Text = L.F("コア{0}", ci), Location = new Point(6, ry + 3), AutoSize = true });
                var bits = Cpu.Bits(Cpu.Cores[ci]);
                for (int t = 0; t < bits.Count; t++)
                {
                    var cb = new CheckBox { Text = L.F("論理{0}", bits[t]), Tag = bits[t], Location = new Point(62 + t * colW, ry), AutoSize = true };
                    cb.CheckedChanged += (s, e) => { if (loading || cur == null) return; cur.Mask = MaskFromBoxes(); UpdateMaskText(); Save(); RefreshItem(); };
                    threadBoxes.Add(cb);
                    pnl.Controls.Add(cb);
                }
                ry += 22;
            }
            grp.Controls.Add(pnl);

            int bx = 12 + pnlW + 12, bw = (615 - bx - 6) / 2, by = y;
            grp.Controls.Add(MakeBtn(L.T("すべて"), bx, by, bw, (s, e) => SetMask(Cpu.Sys)));
            grp.Controls.Add(MakeBtn(L.T("なし"), bx + bw + 6, by, bw, (s, e) => SetMask(0)));
            grp.Controls.Add(MakeBtn(L.T("各コア1個目"), bx, by + 32, bw, (s, e) => SetMask(Cpu.NthThread(0))));
            grp.Controls.Add(MakeBtn(L.T("各コア2個目"), bx + bw + 6, by + 32, bw, (s, e) => SetMask(Cpu.NthThread(1))));
            grp.Controls.Add(new Label { Text = L.T("マスク（16進）"), Location = new Point(bx, by + 76), AutoSize = true });
            tbMask = new TextBox { Location = new Point(bx + bw + 6, by + 72), Size = new Size(bw, 24) };
            tbMask.Leave += (s, e) => ApplyMaskText();
            tbMask.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { ApplyMaskText(); e.SuppressKeyPress = true; } };
            grp.Controls.Add(tbMask);
            lblCount = new Label { Location = new Point(bx, by + 106), Size = new Size(bw * 2 + 6, 72) };
            grp.Controls.Add(lblCount);
            grp.Controls.Add(MakeBtn(L.T("マスクをコピー"), bx, by + 182, bw * 2 + 6, (s, e) =>
            {
                if (cur != null && cur.Mask != 0) try { Clipboard.SetText(cur.Mask.ToString("X")); } catch { }
            }));

            y += 218;
            chkReserve = new CheckBox { Text = L.T("このアプリの起動中は、上のスレッドを予約する（他のアプリに使わせない）"), Location = new Point(12, y), AutoSize = true };
            chkReserve.CheckedChanged += (s, e) => { if (loading || cur == null) return; cur.Reserve = chkReserve.Checked; Save(); RefreshItem(); };
            grp.Controls.Add(chkReserve);
            y += 28;
            var lblPrio = new Label { Text = L.T("優先度"), Location = new Point(12, y + 4), AutoSize = true };
            grp.Controls.Add(lblPrio);
            int px = 12 + TextRenderer.MeasureText(lblPrio.Text, Font).Width + 8;
            cmbPrio = new ComboBox { Location = new Point(px, y), Size = new Size(130, 24), DropDownStyle = ComboBoxStyle.DropDownList };
            cmbPrio.Items.AddRange(Prio.Labels.Select(L.T).ToArray());
            cmbPrio.SelectedIndexChanged += (s, e) => { if (loading || cur == null) return; cur.Priority = cmbPrio.SelectedIndex; Save(); };
            grp.Controls.Add(cmbPrio);
            grp.Controls.Add(new Label { Text = L.T("7-Zip・Unity など重い作業は「通常以下」「低」がおすすめ"), Location = new Point(px + 140, y - 2), Size = new Size(615 - px - 140, 44), ForeColor = Th.Dim, TextAlign = ContentAlignment.MiddleLeft });

            // ---- 下：除外・自動起動・状態
            y = top + 418;
            Controls.Add(new Label { Text = L.T("予約で移動させないプロセス（カンマ区切り。音声・VR 配信・アンチチート・OS の重要プロセスなど）"), Location = new Point(10, y), AutoSize = true });
            tbExclude = new TextBox { Location = new Point(10, y + 20), Size = new Size(840, 48), Multiline = true, ScrollBars = ScrollBars.Vertical, Text = eng.S.ExcludeText };
            tbExclude.Leave += (s, e) => { eng.S.ExcludeText = tbExclude.Text; eng.S.ParseExclude(); Save(); };
            Controls.Add(tbExclude);

            y += 76;
            chkAuto = new CheckBox { Text = L.T("Windows のログオン時に自動起動（管理者権限・UAC の確認なし・トレイに常駐）"), Location = new Point(10, y), AutoSize = true };
            loading = true;
            try { chkAuto.Checked = AutoStart.IsOn(); } catch { }
            loading = false;
            chkAuto.CheckedChanged += (s, e) =>
            {
                if (loading) return;
                string err = AutoStart.Set(chkAuto.Checked);
                if (err != null) { MessageBox.Show(err, "CoreFence"); loading = true; chkAuto.Checked = !chkAuto.Checked; loading = false; return; }
                // 自動起動用に Program Files へコピーしたので、これからはそちらで動かす（設定もコピー済み）
                if (chkAuto.Checked && !AutoStart.RunningFromInstall)
                {
                    MessageBox.Show(L.F("自動起動のため、CoreFence を {0} にコピーしました（設定も一緒にコピーしました）。これからはそちらで動きます。", AutoStart.InstallDir), "CoreFence");
                    try
                    {
                        Process.Start(new ProcessStartInfo(AutoStart.InstallExe, "--restart") { UseShellExecute = false });
                        Quit();
                    }
                    catch (Exception ex) { MessageBox.Show(ex.Message, "CoreFence"); }
                }
            };
            Controls.Add(chkAuto);
            if (!Engine.IsAdmin)
            {
                var btnAdmin = new Button { Text = L.T("管理者として再起動"), AutoSize = true, Location = new Point(680, y - 4) };
                btnAdmin.Click += (s, e) => RestartAsAdmin();
                Controls.Add(btnAdmin);
            }

            y += 30;
            Controls.Add(new Label { Text = L.T("スレッドごとの使用率（%）　オレンジ＝予約中のスレッド"), Location = new Point(10, y), AutoSize = true });
            usage = new UsageView { Location = new Point(10, y + 20), Size = new Size(840, 110), Font = Font };
            Controls.Add(usage);
            y += 138;
            tbStatus = new TextBox { Location = new Point(10, y), Size = new Size(840, ClientSize.Height - y - 10), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
            Controls.Add(tbStatus);
        }

        int threadLabelWidth() => Math.Max(TextRenderer.MeasureText(L.F("論理{0}", Cpu.Logical - 1), Font).Width, TextRenderer.MeasureText(L.F("{0}個目", 2), Font).Width);

        static Button MakeBtn(string text, int x, int y, int w, EventHandler h)
        {
            var b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, 28) };
            b.Click += h;
            return b;
        }

        void BuildTrayMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add(L.T("開く"), null, (s, e) => ShowWindow());
            miPause = new ToolStripMenuItem(eng.Paused ? L.T("再開") : L.T("一時停止"), null, (s, e) => TogglePause());
            menu.Items.Add(miPause);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(L.T("終了（予約を解除）"), null, (s, e) => Quit());
            Th.Apply(menu);
            var old = tray.ContextMenuStrip;
            tray.ContextMenuStrip = menu;
            old?.Dispose();
        }

        // 画面撮影用：使用率をすぐ読む
        // 画面撮影用：使用率のグラフに見本の値を出す（実際の PC の値は使わない）
        public void RefreshLoad()
        {
            var demo = new double[Cpu.Logical];
            for (int i = 0; i < demo.Length; i++) demo[i] = new[] { 0.12, 0.68, 0.08, 0.55, 0.15, 0.61, 0.05, 0.47, 0.10, 0.52, 0.07, 0.44, 0.33, 0.28, 0.25, 0.31 }[i % 16];
            usage?.Update(demo, Cpu.NthThread(1) & ~(Cpu.Cores.Count >= 8 ? Cpu.Cores[6] | Cpu.Cores[7] : 0));
        }

        public void ShowWindow()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 閉じるボタンではトレイに隠れるだけ
            if (!quitting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            base.OnFormClosing(e);
        }

        void TogglePause()
        {
            eng.Paused = !eng.Paused;
            miPause.Text = eng.Paused ? L.T("再開") : L.T("一時停止");
            DoTick();
        }

        public void Quit()
        {
            quitting = true;
            timer.Stop();
            loadTimer?.Stop();
            try { eng.RestoreAll(); } catch { }
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnWindowsThemeChanged;
            tray.Visible = false;
            Application.Exit();
        }

        void RestartAsAdmin()
        {
            try
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--restart") { Verb = "runas", UseShellExecute = true });
                Quit();
            }
            catch { }   // UAC で「いいえ」を押したときなど
        }

        void OnLanguageChanged()
        {
            string code = L.Codes[Math.Max(0, cboLang.SelectedIndex)];
            if (code == L.Lang) return;
            L.Set(code);
            eng.S.Lang = code; Save();
            BeginInvoke((Action)RebuildUi);   // 選択中のコンボボックス自身を作り直すので、イベントが終わってから
        }

        void OnThemeChanged()
        {
            string mode = Th.Modes[Math.Max(0, cboTheme.SelectedIndex)];
            if (mode == Th.Mode) return;
            Th.Set(mode);
            eng.S.Theme = mode; Save();
            BeginInvoke((Action)RebuildUi);
        }

        void OnWindowsThemeChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
        {
            if (Th.Mode != "" || e.Category != Microsoft.Win32.UserPreferenceCategory.General) return;
            BeginInvoke((Action)(() =>
            {
                bool was = Th.Dark;
                Th.Set("");
                if (Th.Dark != was) RebuildUi();
            }));
        }

        void DoTick()
        {
            if (tbStatus == null) return;
            try { eng.Tick(); }
            catch (Exception ex) { eng.StatusText = L.F("エラー：{0}", ex.Message); }
            string t = eng.StatusText.Replace("\r\n", "\n").Replace("\n", "\r\n");
            if (tbStatus.Text != t) tbStatus.Text = t;
            string tip = "CoreFence - " + (eng.Paused ? L.T("一時停止中") : eng.Reserved != 0 ? L.T("予約中") : L.T("待機中"));
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        void Save()
        {
            try { eng.S.Save(iniPath); } catch (Exception ex) { eng.StatusText = L.F("保存できませんでした：{0}", ex.Message); }
        }

        void ReloadList(int select)
        {
            loading = true;
            lstRules.Items.Clear();
            foreach (var r in eng.S.Rules) lstRules.Items.Add(r, r.Enabled);
            loading = false;
            if (select >= 0 && select < lstRules.Items.Count) lstRules.SelectedIndex = select;
            else ShowRule(null);
        }

        // 一覧の表示（名前・[予約]）を今の内容に合わせる
        void RefreshItem()
        {
            int i = lstRules.SelectedIndex;
            if (i < 0) return;
            loading = true;
            var r = lstRules.Items[i];
            bool chk = lstRules.GetItemChecked(i);
            lstRules.Items.RemoveAt(i);
            lstRules.Items.Insert(i, r);
            lstRules.SetItemChecked(i, chk);
            lstRules.SelectedIndex = i;
            loading = false;
        }

        void ShowRule(Rule r)
        {
            cur = r;
            loading = true;
            grp.Visible = r != null;
            lblEmpty.Visible = r == null;
            cmbName.Text = r?.Name ?? "";
            chkSetAff.Checked = r != null && r.SetAffinity;
            cmbMethod.SelectedIndex = r?.Method ?? 0;
            UpdateMethodHint();
            chkReserve.Checked = r != null && r.Reserve;
            cmbPrio.SelectedIndex = r?.Priority ?? 0;
            foreach (var cb in threadBoxes) cb.Checked = r != null && (r.Mask & (1L << (int)cb.Tag)) != 0;
            loading = false;
            UpdateMaskText();
        }

        void UpdateMethodHint()
        {
            lblMethodHint.Text = cmbMethod.SelectedIndex == 1
                ? L.T("負荷が高いときは Windows が他のスレッドも使うことがある。ゲームへの影響が小さい")
                : L.T("Windows が必ず守る。アンチチートに拒否されたときは、代わりに CPU Sets で設定します");
        }

        long MaskFromBoxes()
        {
            long m = 0;
            foreach (var cb in threadBoxes) if (cb.Checked) m |= 1L << (int)cb.Tag;
            return m;
        }

        void SetMask(long m)
        {
            if (cur == null) return;
            cur.Mask = m & Cpu.Sys;
            loading = true;
            foreach (var cb in threadBoxes) cb.Checked = (cur.Mask & (1L << (int)cb.Tag)) != 0;
            loading = false;
            UpdateMaskText(); Save(); RefreshItem();
        }

        void ApplyMaskText()
        {
            if (cur == null) return;
            try
            {
                string v = tbMask.Text.Trim();
                if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) v = v.Substring(2);
                SetMask(v.Length == 0 ? 0 : Convert.ToInt64(v, 16));
            }
            catch { UpdateMaskText(); }
        }

        void UpdateMaskText()
        {
            if (cur == null) { tbMask.Text = ""; lblCount.Text = ""; return; }
            tbMask.Text = cur.Mask.ToString("X");
            lblCount.Text = L.F("{0} スレッドを選択中", Cpu.Bits(cur.Mask).Count) + "\r\n" + L.T("マスクは、起動オプションでスレッドを指定するアプリにも使えます");
        }

        void FillProcessNames()
        {
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Process.GetProcesses()) { try { names.Add(p.ProcessName); } catch { } p.Dispose(); }
            string keep = cmbName.Text;
            loading = true;
            cmbName.Items.Clear();
            cmbName.Items.AddRange(names.ToArray());
            cmbName.Text = keep;
            loading = false;
        }
    }
}
