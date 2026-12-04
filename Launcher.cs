// HarryMarr（ハリーマー・付箋チェックリスト） 起動用 exe
// StickyChecklist.ps1 を埋め込んでおき、PowerShell をこのプロセス内で動かす（コンソール窓なし・実行ポリシーの影響なし）。
// 起動時と、付箋から「更新して再起動」と言われたときに、更新元（共有フォルダ）の exe が新しければ入れ替えて起動し直す。
// ビルドは build.ps1 で行う。
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Windows.Forms;

static class Launcher
{
    const string AppName = Shortcut.AppName;

    [STAThread]
    static int Main()
    {
        string exePath = Assembly.GetExecutingAssembly().Location;
        string baseDir = Path.GetDirectoryName(exePath);
        bool restart = false;

        bool createdNew;
        var mutex = new Mutex(true, @"Local\StickyChecklist", out createdNew);
        if (!createdNew)
        {
            // 更新で起動し直した直後は、前の付箋が閉じきるまで少し待つ
            bool got;
            try { got = mutex.WaitOne(5000); } catch (AbandonedMutexException) { got = true; }
            if (!got) { mutex.Dispose(); return 0; }   // すでに起動中
        }
        try
        {
            // 前回の更新で残った古い exe（.old）は、次に更新するときまで残しておく（新しい版が動かなかったときの戻し用）

            // 起動時: 更新元に新しい版があれば入れ替えて起動し直す
            if (TryUpdate(exePath, baseDir)) { restart = true; return 0; }

            try { WriteIconFile(baseDir); } catch { }   // ショートカット用のアイコンファイルを exe の隣に置く
            try { OfferShortcuts(exePath, baseDir); } catch { }

            string script;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("StickyChecklist.ps1"))
            using (var r = new StreamReader(s, Encoding.UTF8))
            {
                script = r.ReadToEnd();
            }

            try
            {
                var iss = InitialSessionState.CreateDefault();
                using (var rs = RunspaceFactory.CreateRunspace(iss))
                {
                    rs.ApartmentState = ApartmentState.STA;
                    rs.ThreadOptions = PSThreadOptions.UseCurrentThread;
                    rs.Open();
                    using (var ps = PowerShell.Create())
                    {
                        ps.Runspace = rs;
                        ps.AddScript(script).AddParameter("BaseDir", baseDir).AddParameter("IconSource", exePath);
                        ps.Invoke();   // 付箋を閉じるまで戻らない（起動できない致命的エラーは下の catch で表示）
                    }
                    // 起動中に新しい版が見つかって閉じた場合は、入れ替えて起動し直す
                    object flag = rs.SessionStateProxy.GetVariable("restartForUpdate");
                    if (flag is bool && (bool)flag)
                    {
                        TryUpdate(exePath, baseDir);
                        restart = true;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("起動できませんでした。\n\n" + ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            return 0;
        }
        finally
        {
            try { mutex.ReleaseMutex(); } catch { }
            mutex.Dispose();
            if (restart) StartAfterUpdate(exePath, baseDir);
        }
    }

    // 更新元（設定の UpdateFrom、なければ SharedFile と同じフォルダの StickyChecklist.exe）
    static string GetUpdateSource(string baseDir)
    {
        string ini = Path.Combine(baseDir, "StickyChecklist.ini");
        if (!File.Exists(ini)) return null;
        string updateFrom = null, shared = null;
        foreach (string raw in File.ReadAllLines(ini, Encoding.UTF8))
        {
            string l = raw.Trim();
            if (l.Length == 0 || l.StartsWith(";") || l.StartsWith("#") || l.StartsWith("[")) continue;
            int i = l.IndexOf('=');
            if (i <= 0) continue;
            string k = l.Substring(0, i).Trim();
            string v = l.Substring(i + 1).Trim();
            if (v.Length >= 2 && ((v.StartsWith("\"") && v.EndsWith("\"")) || (v.StartsWith("'") && v.EndsWith("'")))) v = v.Substring(1, v.Length - 2).Trim();
            if (k.Equals("UpdateFrom", StringComparison.OrdinalIgnoreCase)) updateFrom = v;
            else if (k.Equals("SharedFile", StringComparison.OrdinalIgnoreCase)) shared = v;
        }
        string p = !string.IsNullOrEmpty(updateFrom) ? updateFrom
                 : !string.IsNullOrEmpty(shared) ? Path.Combine(Path.GetDirectoryName(Resolve(shared, baseDir)), "StickyChecklist.exe")
                 : null;
        return p == null ? null : Resolve(p, baseDir);
    }

    static string Resolve(string p, string baseDir)
    {
        p = Environment.ExpandEnvironmentVariables(p);
        if (!Path.IsPathRooted(p)) p = Path.Combine(baseDir, p);
        return Path.GetFullPath(p);
    }

    // 更新元のほうが新しければ、自分と入れ替える（動いている exe は名前を変えられるので .old にしてから置く）。入れ替えたら true
    // 途中で失敗したとき（ウイルス対策ソフトに新しい exe を消された・止められたなど）は、元の exe に戻して今の版のまま使う
    static bool TryUpdate(string exePath, string baseDir)
    {
        string tmp = exePath + ".new";
        string old = exePath + ".old";
        bool moved = false;
        try
        {
            string src = GetUpdateSource(baseDir);
            if (src == null || !HostReachable(src) || !File.Exists(src)) return false;   // 共有フォルダに届かないときは待たずに今の版で起動
            if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(exePath), StringComparison.OrdinalIgnoreCase)) return false;   // 自分が更新元
            if (File.GetLastWriteTimeUtc(src) <= File.GetLastWriteTimeUtc(exePath).AddSeconds(2)) return false;   // 新しくない
            File.Copy(src, tmp, true);   // 日時もそのままコピーされる
            // コピーした exe が消されたり欠けたりしていないか確かめてから入れ替える
            Thread.Sleep(500);
            if (!File.Exists(tmp) || new FileInfo(tmp).Length != new FileInfo(src).Length) throw new IOException("コピーした exe が見つからないか、大きさが違います");
            try { File.Delete(old); } catch { }
            File.Move(exePath, old);
            moved = true;
            File.Move(tmp, exePath);
            return true;
        }
        catch
        {
            if (moved) Restore(exePath);
            try { File.Delete(tmp); } catch { }
            return false;   // 書き込めない場所などは、今の版のまま使う
        }
    }

    // \\server\... のサーバーに届くか（445 番ポートに 0.8 秒以内につながるか）。届かないパスを開くと Windows が長く待つため先に調べる
    static bool HostReachable(string path)
    {
        if (!path.StartsWith(@"\\")) return true;
        string rest = path.Substring(2);
        int i = rest.IndexOf('\\');
        string host = i > 0 ? rest.Substring(0, i) : rest;
        try
        {
            using (var c = new System.Net.Sockets.TcpClient())
            {
                var ar = c.BeginConnect(host, 445, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(800)) return false;
                c.EndConnect(ar);
                return true;
            }
        }
        catch { return false; }
    }

    // 入れ替えた exe が無くなっていたら、.old（入れ替える前の版）を戻す
    static void Restore(string exePath)
    {
        string old = exePath + ".old";
        try
        {
            if (!File.Exists(old)) return;
            if (File.Exists(exePath)) File.Delete(exePath);
            File.Move(old, exePath);
        }
        catch { }
    }

    // 更新したあとに起動し直す。新しい exe が消されていたり起動できなかったりしたら、前の版に戻して起動する
    static void StartAfterUpdate(string exePath, string baseDir)
    {
        if (!File.Exists(exePath)) Restore(exePath);
        try { Process.Start(new ProcessStartInfo(exePath) { WorkingDirectory = baseDir, UseShellExecute = true }); return; }
        catch { }
        Restore(exePath);
        try { Process.Start(new ProcessStartInfo(exePath) { WorkingDirectory = baseDir, UseShellExecute = true }); } catch { }
    }

    // フォルダを移動していたらショートカットを今の場所に直す。
    // ショートカットが無ければ、初回だけ「デスクトップとスタートアップに登録しますか？」と聞く
    [System.Runtime.InteropServices.DllImport("shell32.dll")]
    static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    // exe に入れてあるアイコンを exe の隣に書き出す（ファイル名はアイコンの中身ごとに変わる）
    static void WriteIconFile(string baseDir)
    {
        Shortcut.WriteIconFile(baseDir);
    }

    static void OfferShortcuts(string exePath, string baseDir)
    {
        try { Shortcut.MigrateOldLinks(); } catch { }   // 前の名前（付箋チェックリスト）のショートカットを付け替える
        bool changed = false;
        try { changed |= Shortcut.Repair(Shortcut.DesktopLink, exePath); } catch { }
        try { changed |= Shortcut.Repair(Shortcut.StartupLink, exePath); } catch { }
        if (changed) { try { SHChangeNotify(0x08000000, 0x1000, IntPtr.Zero, IntPtr.Zero); } catch { } }   // アイコンを読み直してもらう

        string settingsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StickyChecklist");
        string marker = Path.Combine(settingsDir, "shortcut-asked");
        if (File.Exists(marker) || File.Exists(Shortcut.StartupLink)) return;

        Directory.CreateDirectory(settingsDir);
        File.WriteAllText(marker, DateTime.Now.ToString("s"));

        var answer = MessageBox.Show(
            "デスクトップにショートカットを作成し、Windows 起動時に自動で立ち上がるように登録しますか？",
            AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;

        Shortcut.Create(Shortcut.DesktopLink, exePath);
        Shortcut.Create(Shortcut.StartupLink, exePath);
    }
}
