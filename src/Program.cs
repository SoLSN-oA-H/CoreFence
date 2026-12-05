using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// P/Invoke の DLL は System32 からだけ読む（exe の隣に置かれた同名の偽物を読まない）
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace CoreFence
{
    static class Program
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetDefaultDllDirectories(uint flags);
        const uint LOAD_LIBRARY_SEARCH_SYSTEM32 = 0x800;

        [STAThread]
        static int Main(string[] args)
        {
            // これ以降に読み込む DLL は System32 からだけ探す
            try { SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32); } catch { }

            // 開発用の --selftest と --screenshot は、管理者権限では受け付けない（管理者権限で任意の場所にファイルを書かせないため）
            if (args.Contains("--selftest") && !Engine.IsAdminReal) return SelfTest();
            string shot = Engine.IsAdminReal ? null : ArgAfter(args, "--screenshot");

            // 画面撮影のときは、起動中の本物と重ならないよう二重起動の確認をしない
            string mutexName = shot != null ? "CoreFence.Shot." + Guid.NewGuid().ToString("N") : "Local\\CoreFence.SingleInstance";
            Mutex mtx; EventWaitHandle showEvt; bool first;
            try
            {
                mtx = new Mutex(true, mutexName, out first);
                showEvt = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\CoreFence.Show");
            }
            catch (UnauthorizedAccessException)
            {
                // 管理者として動いている CoreFence の印は、普通の権限からは開けない（Windows の整合性レベルの仕組み）
                MessageBox.Show(L.T("CoreFence はすでに起動しています。タスクトレイのアイコンから開いてください。"), "CoreFence", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            using (mtx)
            using (showEvt)
            {
                if (!first)
                {
                    // 管理者として起動し直したときは、前のプロセスが終わるのを少し待つ
                    if (args.Contains("--restart")) { try { first = mtx.WaitOne(10000); } catch (AbandonedMutexException) { first = true; } }
                    if (!first) { showEvt.Set(); return 0; }   // 起動済みなら、その画面を出す
                }

                // 管理者権限でないと他のアプリのスレッドを動かせないので、起動時に UAC で管理者として起動し直す。
                // 「いいえ」を押されたときは、管理者権限なしのまま続ける（画面に警告と「管理者として再起動」ボタンが出る）
                if (shot == null && !Engine.IsAdminReal && !args.Contains("--restart"))
                {
                    try
                    {
                        // 管理者権限の側へ渡す引数は、決まったものだけにする（受け取った引数をそのまま渡さない）
                        string a = (args.Contains("--tray") ? "--tray " : "") + "--restart";
                        Process.Start(new ProcessStartInfo(Application.ExecutablePath, a) { Verb = "runas", UseShellExecute = true });
                        mtx.ReleaseMutex();
                        return 0;
                    }
                    catch (System.ComponentModel.Win32Exception) { }   // UAC で「いいえ」
                }

                string ini = shot != null ? Path.Combine(Path.GetTempPath(), "CoreFence.shot.ini") : IniPath();
                var s = shot != null ? (args.Contains("--empty") ? EmptySettings() : DemoSettings()) : Settings.Load(ini);
                L.Set(ArgAfter(args, "--lang") ?? s.Lang ?? L.Detect());
                Th.Set(ArgAfter(args, "--theme") ?? s.Theme);
                var eng = new Engine { S = s };
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }

                // 自動起動の登録先がずれていたら直す（Program Files のコピーで動いているときだけ）
                if (shot == null && Engine.IsAdminReal) { try { AutoStart.Refresh(); } catch { } }
                // 前回、予約したまま強制終了されていたら、外したままのプロセスを元に戻す
                // 管理者権限がない（UAC で「いいえ」）ときは、ほとんどのプロセスを戻せないのに記録だけ消えてしまうので、管理者として起動したときまで残す
                if (shot == null) { eng.StatePath = ini + ".reserve"; if (Engine.IsAdminReal) { try { eng.RecoverAfterCrash(); } catch { } } }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                if (shot != null)
                {
                    // README 用の画面撮影：どのプロセスにも触らない
                    eng.OnlyPids = new HashSet<int>();
                    Engine.ShowAsAdmin = true;
                    var f = new MainForm(eng, ini) { StartPosition = FormStartPosition.Manual, Location = new Point(-5000, 0), ShowInTaskbar = false };
                    f.Show();
                    f.RefreshLoad();
                    Application.DoEvents();
                    using (var bmp = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height)); bmp.Save(shot); }
                    f.Quit();
                    try { File.Delete(ini); } catch { }
                    return 0;
                }

                // どんな終わり方でも、予約で動かしたプロセスを元に戻す
                Application.ApplicationExit += (s2, e2) => { try { eng.RestoreAll(); } catch { } };
                AppDomain.CurrentDomain.ProcessExit += (s2, e2) => { try { eng.RestoreAll(); } catch { } };
                AppDomain.CurrentDomain.UnhandledException += (s2, e2) => { try { eng.RestoreAll(); } catch { } };
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s2, e2) =>
                {
                    try { eng.RestoreAll(); } catch { }
                    MessageBox.Show(L.F("エラー：{0}", e2.Exception.Message), "CoreFence", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    Application.Exit();
                };

                var form = new MainForm(eng, ini);
                var waiter = new Thread(() =>
                {
                    while (true)
                    {
                        showEvt.WaitOne();
                        try { form.BeginInvoke((Action)form.ShowWindow); } catch { return; }
                    }
                }) { IsBackground = true };
                waiter.Start();

                if (!args.Contains("--tray")) form.Show();
                Application.Run();
            }
            return 0;
        }

        static string ArgAfter(string[] a, string key)
        {
            int i = Array.IndexOf(a, key);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        // exe と同じフォルダに書き込めればそこ（持ち運び用）、書き込めなければ %APPDATA%\CoreFence
        static string IniPath()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            string local = Path.Combine(dir, "CoreFence.ini");
            if (File.Exists(local)) return local;
            try
            {
                string probe = Path.Combine(dir, "CoreFence.write-test");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return local;
            }
            catch
            {
                string ad = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CoreFence");
                Directory.CreateDirectory(ad);
                return Path.Combine(ad, "CoreFence.ini");
            }
        }

        static Settings EmptySettings() { var s = new Settings(); s.ParseExclude(); return s; }

        // 画面撮影用のルールの例
        static Settings DemoSettings()
        {
            var s = new Settings();
            long game = Cpu.NthThread(1) & ~(Cpu.Cores.Count >= 8 ? Cpu.Cores[6] | Cpu.Cores[7] : 0);
            s.Rules.Add(new Rule { Name = "Game", SetAffinity = false, Mask = game, Reserve = true, ReserveMask = game });
            s.Rules.Add(new Rule { Name = "7zG", SetAffinity = false, Mask = Cpu.Sys, Priority = 4 });
            s.Rules.Add(new Rule { Name = "Unity", SetAffinity = false, Mask = Cpu.Sys, Priority = 4 });
            s.ParseExclude();
            return s;
        }

        // ダミーのプロセス 2 つだけを対象に、予約・解除が正しく動くか確かめる（開発用）
        static int SelfTest()
        {
            var log = new StringBuilder();
            Process Start(string exe, string a) => Process.Start(new ProcessStartInfo(exe, a) { UseShellExecute = false, CreateNoWindow = true });
            var ruleApp = Start(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.1");
            var other = Start(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c ping -n 61 127.0.0.2 >nul");
            Thread.Sleep(500);
            var s = new Settings();
            // 動かすスレッド（FF）と予約するスレッド（各コア 2 個目）を別にする
            s.Rules.Add(new Rule { Name = "PING", SetAffinity = true, Mask = 0xFF & Cpu.Sys, Reserve = true, ReserveMask = Cpu.NthThread(1) & Cpu.Sys, Priority = 4 });
            s.ParseExclude();
            var eng = new Engine { S = s, OnlyPids = new HashSet<int> { ruleApp.Id, other.Id } };
            string Aff(Process p) { p.Refresh(); return p.ProcessorAffinity.ToInt64().ToString("X"); }
            try
            {
                log.AppendLine("cores=" + string.Join(",", Cpu.Cores.Select(c => c.ToString("X"))));
                log.AppendLine("before: rule=" + Aff(ruleApp) + " other=" + Aff(other));
                eng.Tick();
                ruleApp.Refresh();
                log.AppendLine("reserving: rule=" + Aff(ruleApp) + " prio=" + ruleApp.PriorityClass + " other=" + Aff(other) + " reserved=" + eng.Reserved.ToString("X"));
                // アプリが自分でアフィニティを全スレッドに戻した場合（ベンチマークソフトなど）、次の確認で外し直すか
                other.ProcessorAffinity = new IntPtr(Cpu.Sys);
                log.AppendLine("self-reset: other=" + Aff(other));
                eng.Tick();
                log.AppendLine("re-moved: other=" + Aff(other));
                ruleApp.Kill(); ruleApp.WaitForExit();
                eng.Tick();
                log.AppendLine("after: other=" + Aff(other) + " reserved=" + eng.Reserved.ToString("X"));
                CpuSets.Set(other.Id, 0x0F0F & Cpu.Sys);
                log.AppendLine("cpusets: other=" + CpuSets.Get(other.Id).ToString("X") + " affinity=" + Aff(other));
                var l1 = CpuLoad.Read(); Thread.Sleep(500); var l2 = CpuLoad.Read();
                log.AppendLine("load: " + string.Join(",", l2.Select(x => ((int)(x * 100)).ToString())));

                // ルールの方法の切り替え：CPU Sets だけ → アフィニティ → CPU Sets
                var app2 = Start(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.3");
                Thread.Sleep(300);
                var s2 = new Settings();
                var r2 = new Rule { Name = "PING", SetAffinity = true, Mask = 0x0F0F & Cpu.Sys, Method = 1 };
                s2.Rules.Add(r2); s2.ParseExclude();
                var eng2 = new Engine { S = s2, OnlyPids = new HashSet<int> { app2.Id } };
                long full = app2.ProcessorAffinity.ToInt64();
                eng2.Tick();
                log.AppendLine("method=cpusets: cpusets=" + CpuSets.Get(app2.Id).ToString("X") + " affinity=" + Aff(app2) + " (start " + full.ToString("X") + ")");
                r2.Method = 0; eng2.Tick();
                log.AppendLine("method=affinity: cpusets=" + CpuSets.Get(app2.Id).ToString("X") + " affinity=" + Aff(app2));
                r2.Method = 1; eng2.Tick();
                log.AppendLine("method=cpusets again: cpusets=" + CpuSets.Get(app2.Id).ToString("X") + " affinity=" + Aff(app2));
                r2.SetAffinity = false; eng2.Tick();
                log.AppendLine("rule off: cpusets=" + CpuSets.Get(app2.Id).ToString("X") + " affinity=" + Aff(app2));
                log.AppendLine("status: " + eng2.StatusText.Replace("\r\n", " | "));
                // アフィニティで付けたあとルールをオフにすると、全スレッドに戻るか
                r2.SetAffinity = true; r2.Method = 0; eng2.Tick();
                log.AppendLine("affinity again: " + Aff(app2));
                r2.SetAffinity = false; eng2.Tick();
                log.AppendLine("rule off after affinity: " + Aff(app2) + " (expect " + Cpu.Sys.ToString("X") + ")");

                // 強制終了からの復旧：予約で外れた形のアフィニティのプロセスを、記録ファイルから戻すか
                string state = Path.Combine(Path.GetTempPath(), "CoreFence.selftest.reserve");
                File.WriteAllText(state, "AAA");
                app2.ProcessorAffinity = new IntPtr(Cpu.Sys & ~0xAAAL);
                log.AppendLine("crash state: " + Aff(app2));
                new Engine { S = s2, StatePath = state }.RecoverAfterCrash();
                log.AppendLine("after recover: " + Aff(app2) + " state file left: " + File.Exists(state));

                // 設定ファイルが開けないとき：既定で動き、保存もしない
                string ini = Path.Combine(Path.GetTempPath(), "CoreFence.selftest.ini");
                File.WriteAllText(ini, "[Rule]\r\nName=X\r\n");
                using (new FileStream(ini, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    var bad = Settings.Load(ini);
                    log.AppendLine("locked ini: rules=" + bad.Rules.Count + " error=" + (bad.LoadError != null));
                    bad.Rules.Add(new Rule { Name = "Y" });
                    try { bad.Save(ini); log.AppendLine("save skipped: ok"); } catch (Exception ex) { log.AppendLine("save threw: " + ex.Message); }
                }
                log.AppendLine("ini after: " + File.ReadAllText(ini).Replace("\r\n", "\\n"));
                // 1.0.0 の設定ファイル（ReserveMask なし）は、動かすスレッドと同じスレッドを予約する
                File.WriteAllText(ini, "[Rule]\r\nName=X\r\nMask=AAA\r\nReserve=True\r\n");
                var old = Settings.Load(ini);
                log.AppendLine("old ini: mask=" + old.Rules[0].Mask.ToString("X") + " reserveMask=" + old.Rules[0].ReserveMask.ToString("X"));
                old.Rules[0].ReserveMask = 0xFFF & Cpu.Sys; old.Save(ini);
                var again = Settings.Load(ini);
                log.AppendLine("roundtrip: mask=" + again.Rules[0].Mask.ToString("X") + " reserveMask=" + again.Rules[0].ReserveMask.ToString("X"));
                // 古い設定の除外リストに、起動元（explorer・steam）が 1 回だけ足されるか
                File.WriteAllText(ini, "[General]\r\nExclude=audiodg, Steam\r\n");
                var mig = Settings.Load(ini);
                log.AppendLine("migrated exclude: " + mig.ExcludeText);
                mig.Save(ini);
                log.AppendLine("after save+reload: " + Settings.Load(ini).ExcludeText);

                // 予約中に起動されて制限を受け継いだルールのアプリは、全スレッドに戻すか
                var app3 = Start(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.4");
                Thread.Sleep(300);
                app3.ProcessorAffinity = new IntPtr(Cpu.Sys & ~0x2AAL);
                var s3 = new Settings();
                s3.Rules.Add(new Rule { Name = "PING", SetAffinity = false, Reserve = true, ReserveMask = 0x2AA & Cpu.Sys });
                s3.ParseExclude();
                var eng3 = new Engine { S = s3, OnlyPids = new HashSet<int> { app3.Id } };
                log.AppendLine("inherited before: " + Aff(app3));
                eng3.Tick();
                log.AppendLine("inherited after: " + Aff(app3) + " (expect " + Cpu.Sys.ToString("X") + ") status: " + eng3.StatusText.Replace("\r\n", " | "));
                try { app3.Kill(); } catch { }

                // 複数起動：古い順で 1 個目と 2 個目に、別々のスレッドを当てる（「すべて」のルールは番号付きのルールが無い起動に当たる）
                var i1 = Start(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.5");
                Thread.Sleep(300);
                var i2 = Start(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.6");
                Thread.Sleep(300);
                var i3 = Start(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.7");
                Thread.Sleep(300);
                var s4 = new Settings();
                s4.Rules.Add(new Rule { Name = "PING", SetAffinity = true, Mask = 0x0F & Cpu.Sys });                 // すべて（1 個目と 3 個目）
                s4.Rules.Add(new Rule { Name = "PING", SetAffinity = true, Mask = 0xF0 & Cpu.Sys, Instance = 2 });   // 2 個目
                s4.ParseExclude();
                var eng4 = new Engine { S = s4, OnlyPids = new HashSet<int> { i1.Id, i2.Id, i3.Id } };
                eng4.Tick();
                log.AppendLine("instances: 1st=" + Aff(i1) + " 2nd=" + Aff(i2) + " 3rd=" + Aff(i3) + " (expect F, F0, F)");
                // 1 個目が終わると、残りが繰り上がる（元の 2 個目が 1 個目に）
                i1.Kill(); i1.WaitForExit();
                eng4.Tick();
                log.AppendLine("after 1st exits: old2nd=" + Aff(i2) + " old3rd=" + Aff(i3) + " (expect F, F0)");
                log.AppendLine("status: " + eng4.StatusText.Replace("\r\n", " | "));
                // ルールを無効にしたら、付けていたアフィニティを外す（外さないと、ルールが無いのに制限が残る）
                foreach (var r in s4.Rules) r.Enabled = false;
                eng4.Tick();
                log.AppendLine("rules disabled: old2nd=" + Aff(i2) + " old3rd=" + Aff(i3) + " (expect " + Cpu.Sys.ToString("X") + ", " + Cpu.Sys.ToString("X") + ")");
                log.AppendLine("status: " + eng4.StatusText.Replace("\r\n", " | "));
                try { i2.Kill(); } catch { }
                try { i3.Kill(); } catch { }

                // 予約中に「移動させないプロセス」に足したら、外していたスレッドをすぐ戻す
                var r5 = Start(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.8");
                var o5 = Start(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c ping -n 61 127.0.0.9 >nul");
                Thread.Sleep(300);
                var s5 = new Settings();
                s5.Rules.Add(new Rule { Name = "PING", SetAffinity = false, Reserve = true, ReserveMask = Cpu.NthThread(1) & Cpu.Sys });
                s5.ParseExclude();
                var eng5 = new Engine { S = s5, OnlyPids = new HashSet<int> { r5.Id, o5.Id } };
                string o5Before = Aff(o5);
                eng5.Tick();
                log.AppendLine("exclude while reserved: moved=" + Aff(o5) + " (expect " + (Cpu.Sys & ~Cpu.NthThread(1)).ToString("X") + ")");
                s5.ExcludeText += ", cmd"; s5.ParseExclude();
                eng5.Tick();
                log.AppendLine("exclude while reserved: after adding cmd=" + Aff(o5) + " (expect " + o5Before + ")");
                // 予約が終わったときに、戻したものをもう一度変えないか
                r5.Kill(); r5.WaitForExit();
                eng5.Tick();
                log.AppendLine("exclude while reserved: after reserve ends=" + Aff(o5) + " (expect " + o5Before + ") reserved=" + eng5.Reserved.ToString("X"));
                try { o5.Kill(); } catch { }

                // 64 スレッドの CPU では ReserveMask=FFFFFFFFFFFFFFFF も正しい値（読み込み後に Mask で上書きされないか）
                File.WriteAllText(ini, "[Rule]\r\nName=X\r\nMask=3\r\nReserve=True\r\nReserveMask=" + Cpu.Sys.ToString("X") + "\r\n");
                log.AppendLine("full reserveMask: " + Settings.Load(ini).Rules[0].ReserveMask.ToString("X") + " (expect " + Cpu.Sys.ToString("X") + ")");
                File.Delete(ini);

                // 自動起動の登録状態を読めるか（登録はしない）
                log.AppendLine("autostart on: " + AutoStart.IsOn() + " path: " + (AutoStart.RegisteredPath() ?? "(none)") + " install: " + AutoStart.InstallExe);
                try { app2.Kill(); } catch { }
            }
            catch (Exception ex) { log.AppendLine("ERROR " + ex); }
            finally
            {
                try { if (!ruleApp.HasExited) ruleApp.Kill(); } catch { }
                try { if (!other.HasExited) other.Kill(); } catch { }
            }
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selftest.txt"), log.ToString(), new UTF8Encoding(true));
            return 0;
        }
    }
}
