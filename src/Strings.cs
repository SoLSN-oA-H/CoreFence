using System;
using System.Collections.Generic;
using System.Globalization;

namespace CoreFence
{
    // 画面の文字の翻訳。キーは日本語の原文、値は { 中文（简体）, English, 한국어 }。
    // L.T("原文") / L.F("原文 {0}", 引数) で使う。見つからなければ原文（日本語）をそのまま出す。
    public static class L
    {
        public static readonly string[] Codes = { "ja", "zh", "en", "ko" };
        public static readonly string[] Names = { "日本語", "中文（简体）", "English", "한국어" };

        public static string Lang { get; private set; } = "ja";

        public static void Set(string code) => Lang = Array.IndexOf(Codes, code) >= 0 ? code : Detect();

        // Windows の表示言語から選ぶ（初回だけ）
        public static string Detect()
        {
            string two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return two == "ja" ? "ja" : two == "zh" ? "zh" : two == "ko" ? "ko" : "en";
        }

        public static string FontName =>
            Lang == "zh" ? "Microsoft YaHei UI" : Lang == "ko" ? "Malgun Gothic" : Lang == "en" ? "Segoe UI" : "Yu Gothic UI";

        public static string T(string ja)
        {
            if (Lang == "ja" || ja == null) return ja;
            if (!Map.TryGetValue(ja, out var v)) return ja;
            int i = Lang == "zh" ? 0 : Lang == "en" ? 1 : 2;
            return string.IsNullOrEmpty(v[i]) ? ja : v[i];
        }

        public static string F(string ja, params object[] args)
        {
            try { return string.Format(T(ja), args); }
            catch (FormatException) { return string.Format(ja, args); }
        }

        // 翻訳の抜けを調べる（開発用）
        public static IEnumerable<string> Keys => Map.Keys;
        public static bool Has(string ja) => Map.ContainsKey(ja);

        static readonly Dictionary<string, string[]> Map = new Dictionary<string, string[]>
        {
            // ---- 上の行
            ["Windows に合わせる"] = new[] { "跟随 Windows", "Match Windows", "Windows 설정 따르기" },
            ["ライト"] = new[] { "浅色", "Light", "라이트" },
            ["ダーク"] = new[] { "深色", "Dark", "다크" },
            ["♥ 開発者を支援"] = new[] { "♥ 支持开发者", "♥ Support the developer", "♥ 개발자 후원" },
            ["Ko-fi（クレジットカード・PayPal）"] = new[] { "Ko-fi（信用卡・PayPal）", "Ko-fi (credit card / PayPal)", "Ko-fi(신용카드・PayPal)" },
            ["爱发电（支付宝・微信支付）"] = new[] { "爱发电（支付宝・微信支付）", "Afdian (Alipay / WeChat Pay)", "爱发电(알리페이・위챗페이)" },
            ["GitHub Sponsors（クレジットカードなど）"] = new[] { "GitHub Sponsors（信用卡等）", "GitHub Sponsors (credit card, etc.)", "GitHub Sponsors(신용카드 등)" },
            ["（管理者権限なし）"] = new[] { "（无管理员权限）", "(not administrator)", "(관리자 권한 없음)" },

            // ---- ルール
            ["ルール（チェック＝有効）"] = new[] { "规则（勾选＝启用）", "Rules (checked = enabled)", "규칙(체크 = 사용)" },
            ["追加"] = new[] { "添加", "Add", "추가" },
            ["削除"] = new[] { "删除", "Delete", "삭제" },
            ["(名前なし)"] = new[] { "（无名称）", "(no name)", "(이름 없음)" },
            ["予約"] = new[] { "预留", "reserve", "예약" },
            ["ルールの設定"] = new[] { "规则设置", "Rule settings", "규칙 설정" },
            ["プロセス名（.exe なし。▼で実行中から選べる）"] = new[] { "进程名（不含 .exe。可用 ▼ 从运行中的进程选择）", "Process name (no .exe; ▼ lists running apps)", "프로세스 이름(.exe 제외. ▼로 실행 중인 것에서 선택)" },
            ["このアプリを「動かすスレッド」で動かす"] = new[] { "让此程序在「运行线程」上运行", "Run this app on its \"run threads\"", "이 앱을 '실행 스레드'에서 실행" },
            ["下の表で選ぶもの："] = new[] { "下表选择的是：", "The table below sets:", "아래 표에서 고르는 것:" },
            ["動かすスレッド（{0}）"] = new[] { "运行线程（{0}）", "Run threads ({0})", "실행 스레드({0})" },
            ["予約するスレッド（{0}）"] = new[] { "预留线程（{0}）", "Reserved threads ({0})", "예약 스레드({0})" },
            ["動かすスレッドと同じにする"] = new[] { "设为与运行线程相同", "Same as run threads", "실행 스레드와 같게" },
            ["予約するスレッドと同じにする"] = new[] { "设为与预留线程相同", "Same as reserved threads", "예약 스레드와 같게" },
            ["{0}: 予約するスレッドが選ばれていません"] = new[] { "{0}：未选择预留线程", "{0}: no reserved threads are selected", "{0}: 예약 스레드가 선택되지 않았습니다" },
            ["アフィニティ（強い指定）"] = new[] { "相关性（强制指定）", "Affinity (strict)", "선호도(강한 지정)" },
            ["CPU Sets（弱い指定）"] = new[] { "CPU Sets（宽松指定）", "CPU Sets (soft)", "CPU Sets(약한 지정)" },
            ["Windows が必ず守る。アンチチートに拒否されたときは、代わりに CPU Sets で設定します"] = new[] { "Windows 一定遵守。被反作弊拒绝时改用 CPU Sets 设置", "Always enforced by Windows. If anti-cheat refuses, CPU Sets are used instead", "Windows가 반드시 지킴. 안티치트가 거부하면 대신 CPU Sets로 설정합니다" },
            ["負荷が高いときは Windows が他のスレッドも使うことがある。ゲームへの影響が小さい"] = new[] { "负载高时 Windows 也可能使用其他线程。对游戏影响较小", "Windows may use other threads under heavy load. Gentler on games", "부하가 높으면 Windows가 다른 스레드도 쓸 수 있음. 게임에 영향이 적음" },
            ["CPU Sets を設定できません（{0}）"] = new[] { "无法设置 CPU Sets（{0}）", "Can't set CPU Sets ({0})", "CPU Sets를 설정할 수 없습니다({0})" },
            ["CoreFence はすでに起動しています。タスクトレイのアイコンから開いてください。"] = new[] { "CoreFence 已在运行。请从任务栏托盘图标打开。", "CoreFence is already running. Open it from the tray icon.", "CoreFence가 이미 실행 중입니다. 트레이 아이콘에서 여세요." },
            ["Program Files にコピーできませんでした（{0}）"] = new[] { "无法复制到 Program Files（{0}）", "Could not copy to Program Files ({0})", "Program Files에 복사하지 못했습니다({0})" },
            ["登録できませんでした（{0}）"] = new[] { "无法注册（{0}）", "Could not register it ({0})", "등록하지 못했습니다({0})" },
            ["設定ファイルを読めませんでした（{0}）。変更は保存されません"] = new[] { "无法读取设置文件（{0}）。更改不会被保存", "Could not read the settings file ({0}). Changes will not be saved", "설정 파일을 읽지 못했습니다({0}). 변경 내용은 저장되지 않습니다" },
            ["自動起動のため、CoreFence を {0} にコピーしました（設定も一緒にコピーしました）。これからはそちらで動きます。"] = new[] { "为了自动启动，已将 CoreFence 复制到 {0}（设置也一并复制）。之后将在那里运行。", "For auto-start, CoreFence was copied to {0} (with its settings). It will run from there from now on.", "자동 시작을 위해 CoreFence를 {0}에 복사했습니다(설정도 함께 복사). 앞으로는 그곳에서 실행됩니다." },
            ["すべての起動"] = new[] { "所有实例", "All instances", "모든 실행" },
            ["{0}個目の起動"] = new[] { "第 {0} 个实例", "Instance #{0}", "{0}번째 실행" },
            ["複製"] = new[] { "复制", "Copy", "복제" },
            ["CPU Sets で設定しました"] = new[] { "已用 CPU Sets 设置", "Set with CPU Sets", "CPU Sets로 설정했습니다" },
            ["予約中に起動されて受け継いだスレッドの制限を外しました"] = new[] { "已解除预留期间启动时继承的线程限制", "Removed the thread limit it inherited by starting during a reservation", "예약 중에 실행되어 물려받은 스레드 제한을 해제했습니다" },
            ["予約中に、予約で移動したアプリから起動されたため、ほかのアプリ用の制限（{0}）を受け継いでいます。予約が「なし」の間に起動し直すか、起動元のアプリを「予約で移動させないプロセス」に入れてください"] = new[] {
                "由于在预留期间从被移动的程序启动，继承了给其他程序的限制（{0}）。请在预留为「无」时重新启动，或把启动它的程序加入「预留时不移动的进程」",
                "It was started during a reservation from an app that had been moved, so it inherited the limit meant for other apps ({0}). Restart it while nothing is reserved, or add the app that launches it to \"Processes never moved by a reservation\"",
                "예약 중에 옮겨진 앱에서 실행되어, 다른 앱용 제한({0})을 물려받았습니다. 예약이 '없음'일 때 다시 실행하거나, 실행한 앱을 '예약 때 옮기지 않을 프로세스'에 넣으세요" },
            ["起動オプションなどでスレッドが {0} に決められているため、CPU Sets が効きません（起動オプションの --affinity を消してください）"] = new[] { "线程已被启动参数等固定为 {0}，CPU Sets 不起作用（请删除启动参数中的 --affinity）", "Its threads are fixed to {0} (e.g. by a launch option), so CPU Sets have no effect (remove --affinity from the launch options)", "실행 옵션 등으로 스레드가 {0}(으)로 정해져 있어 CPU Sets가 효과가 없습니다(실행 옵션의 --affinity를 지우세요)" },
            ["スレッドごとの使用率（%）　オレンジ＝予約中のスレッド"] = new[] { "各线程使用率（%）　橙色＝预留中的线程", "Usage per thread (%)   orange = reserved threads", "스레드별 사용률(%)　주황색 = 예약 중인 스레드" },
            ["コア{0}"] = new[] { "核心{0}", "Core {0}", "코어{0}" },
            ["{0}個目"] = new[] { "第{0}个", "Thread {0}", "{0}번째" },
            ["論理{0}"] = new[] { "逻辑{0}", "CPU {0}", "논리{0}" },
            ["すべて"] = new[] { "全部", "All", "전부" },
            ["なし"] = new[] { "无", "None", "없음" },
            ["各コア1個目"] = new[] { "每核第1个", "1st of each core", "각 코어 1번째" },
            ["各コア2個目"] = new[] { "每核第2个", "2nd of each core", "각 코어 2번째" },
            ["マスク（16進）"] = new[] { "掩码（十六进制）", "Mask (hex)", "마스크(16진수)" },
            ["{0} スレッドを選択中"] = new[] { "已选择 {0} 个线程", "{0} threads selected", "{0}개 스레드 선택됨" },
            ["マスクをコピー"] = new[] { "复制掩码", "Copy mask", "마스크 복사" },
            ["このアプリの起動中は「予約するスレッド」を予約する（他のアプリに使わせない）"] = new[] { "此程序运行时预留「预留线程」（不让其他程序使用）", "While this app runs, reserve its \"reserved threads\" (keep other apps off them)", "이 앱이 실행 중일 때 '예약 스레드'를 예약(다른 앱이 쓰지 못하게)" },
            ["優先度"] = new[] { "优先级", "Priority", "우선순위" },
            ["変更しない"] = new[] { "不更改", "Don't change", "변경 안 함" },
            ["高"] = new[] { "高", "High", "높음" },
            ["通常以上"] = new[] { "高于正常", "Above normal", "보통 초과" },
            ["通常"] = new[] { "正常", "Normal", "보통" },
            ["通常以下"] = new[] { "低于正常", "Below normal", "보통 미만" },
            ["低"] = new[] { "低", "Low", "낮음" },
            ["7-Zip・Unity など重い作業は「通常以下」「低」がおすすめ"] = new[] { "7-Zip、Unity 等繁重任务建议设为「低于正常」或「低」", "For heavy work like 7-Zip or Unity, \"Below normal\" or \"Low\" is recommended", "7-Zip・Unity 같은 무거운 작업은 '보통 미만'·'낮음' 추천" },

            // ---- 下
            ["予約で移動させないプロセス（カンマ区切り。音声・VR 配信・アンチチート・OS の重要プロセスなど）"] = new[] { "预留时不移动的进程（逗号分隔。音频、VR 串流、反作弊、系统关键进程等）", "Processes never moved by a reservation (comma-separated: audio, VR streaming, anti-cheat, critical OS processes, etc.)", "예약 때 옮기지 않을 프로세스(쉼표 구분. 오디오・VR 스트리밍・안티치트・OS 중요 프로세스 등)" },
            ["Windows のログオン時に自動起動（管理者権限・UAC の確認なし・トレイに常駐）"] = new[] { "登录 Windows 时自动启动（管理员权限、无 UAC 确认、常驻托盘）", "Start at Windows sign-in (as administrator, no UAC prompt, in the tray)", "Windows 로그온 시 자동 시작(관리자 권한・UAC 확인 없음・트레이 상주)" },
            ["管理者として再起動"] = new[] { "以管理员身份重启", "Restart as administrator", "관리자로 다시 시작" },
            ["解除できませんでした（管理者権限が必要です）"] = new[] { "无法取消（需要管理员权限）", "Could not remove it (administrator rights required)", "해제하지 못했습니다(관리자 권한 필요)" },

            // ---- トレイ
            ["開く"] = new[] { "打开", "Open", "열기" },
            ["一時停止"] = new[] { "暂停", "Pause", "일시 정지" },
            ["再開"] = new[] { "继续", "Resume", "다시 시작" },
            ["終了（予約を解除）"] = new[] { "退出（取消预留）", "Exit (release reservations)", "종료(예약 해제)" },
            ["一時停止中"] = new[] { "已暂停", "Paused", "일시 정지 중" },
            ["予約中"] = new[] { "预留中", "Reserving", "예약 중" },
            ["待機中"] = new[] { "待机中", "Waiting", "대기 중" },

            // ---- 状態
            ["一時停止中（予約は解除済み）"] = new[] { "已暂停（预留已取消）", "Paused (reservations released)", "일시 정지 중(예약 해제됨)" },
            ["動作中"] = new[] { "运行中", "Running", "동작 중" },
            ["※管理者権限なし：多くのプロセスを変更できません"] = new[] { "※无管理员权限：许多进程无法更改", "* Not administrator: many processes can't be changed", "※관리자 권한 없음: 많은 프로세스를 변경할 수 없습니다" },
            ["左の「追加」でルールを作ってください"] = new[] { "请用左侧的「添加」创建规则", "Create a rule with \"Add\" on the left", "왼쪽의 '추가'로 규칙을 만드세요" },
            ["起動中"] = new[] { "运行中", "running", "실행 중" },
            ["停止中"] = new[] { "未运行", "not running", "실행 안 함" },
            ["予約中のスレッド：{0}"] = new[] { "预留中的线程：{0}", "Reserved threads: {0}", "예약 중인 스레드: {0}" },
            ["予約のため移動したプロセス：{0}　移動できなかったプロセス：{1}（主に OS の保護プロセス）"] = new[] { "因预留而移动的进程：{0}　无法移动的进程：{1}（主要是系统受保护进程）", "Processes moved for the reservation: {0}   Could not move: {1} (mostly protected OS processes)", "예약으로 옮긴 프로세스: {0}　옮기지 못한 프로세스: {1}(주로 OS 보호 프로세스)" },
            ["{0}: 実際に使っているスレッド {1} が予約 {2} と違います"] = new[] { "{0}：实际使用的线程 {1} 与预留 {2} 不一致", "{0}: the threads it actually uses, {1}, differ from the reservation {2}", "{0}: 실제로 쓰는 스레드 {1}이(가) 예약 {2}와 다릅니다" },
            ["アフィニティを変更できません（{0}）"] = new[] { "无法更改相关性（{0}）", "Can't change affinity ({0})", "선호도를 변경할 수 없습니다({0})" },
            ["優先度を変更できません（{0}）"] = new[] { "无法更改优先级（{0}）", "Can't change priority ({0})", "우선순위를 변경할 수 없습니다({0})" },
            ["エラー：{0}"] = new[] { "错误：{0}", "Error: {0}", "오류: {0}" },
            ["保存できませんでした：{0}"] = new[] { "无法保存：{0}", "Could not save: {0}", "저장하지 못했습니다: {0}" },
        };
    }
}
