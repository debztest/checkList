// ショートカット（.lnk）の作成・読み取り。StickyChecklist.exe とセットアップの両方で使う。
using System;
using System.IO;
using System.Reflection;

static class Shortcut
{
    public const string AppName = "HarryMarr";   // ハリーマー（付箋チェックリスト）
    static readonly string[] OldNames = { "付箋チェックリスト" };   // 前の名前（ショートカットを新しい名前に付け替える）

    public static string DesktopLink
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk"); }
    }

    public static string StartupLink
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), AppName + ".lnk"); }
    }

    public static void Create(string lnkPath, string target)
    {
        object lnk = Open(lnkPath);
        Type lt = lnk.GetType();
        lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { target });
        lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(target) });
        lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { target + ",0" });
        lt.InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { AppName });
        lt.InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
    }

    // ショートカットの起動先（無ければ null）
    public static string GetTarget(string lnkPath)
    {
        if (!File.Exists(lnkPath)) return null;
        object lnk = Open(lnkPath);
        return (string)lnk.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, lnk, null);
    }

    // ショートカットがあって、別の場所の exe を指していたら、今の exe に向け直す
    public static bool Repair(string lnkPath, string exePath)
    {
        string current = GetTarget(lnkPath);
        if (current == null || string.Equals(current, exePath, StringComparison.OrdinalIgnoreCase)) return false;
        Create(lnkPath, exePath);
        return true;
    }

    // 前の名前のショートカット（デスクトップ・スタートアップ）を今の名前に付け替える。両方あれば前の名前のほうを消す
    public static void MigrateOldLinks()
    {
        foreach (var folder in new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.Startup })
        {
            string dir = Environment.GetFolderPath(folder);
            string now = Path.Combine(dir, AppName + ".lnk");
            foreach (string old in OldNames)
            {
                string oldLnk = Path.Combine(dir, old + ".lnk");
                try
                {
                    if (!File.Exists(oldLnk)) continue;
                    if (!File.Exists(now))
                    {
                        string target = GetTarget(oldLnk);
                        if (!string.IsNullOrEmpty(target)) Create(now, target);   // 説明も新しい名前で作り直す
                    }
                    if (File.Exists(now)) File.Delete(oldLnk);
                }
                catch { }
            }
        }
    }

    static object Open(string lnkPath)
    {
        Type t = Type.GetTypeFromProgID("WScript.Shell");
        object shell = Activator.CreateInstance(t);
        return t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
    }
}
