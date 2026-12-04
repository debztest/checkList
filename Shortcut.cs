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

    public const string IconResourceName = "HarryMarr.ico";   // exe・セットアップに入れてあるアイコン

    // exe と同じフォルダに置くアイコンのファイル名。中身が変わると名前も変わる（HarryMarr-1a2b3c4d.ico）。
    // 同じ名前のまま中身だけ変えると、Windows が覚えている古い絵が使われ続けるため
    static string iconFileName;
    public static string IconFileName
    {
        get
        {
            if (iconFileName != null) return iconFileName;
            byte[] bytes = IconBytes();
            string tag = "";
            if (bytes != null)
                using (var md5 = System.Security.Cryptography.MD5.Create())
                    tag = "-" + BitConverter.ToString(md5.ComputeHash(bytes), 0, 4).Replace("-", "").ToLowerInvariant();
            iconFileName = "HarryMarr" + tag + ".ico";
            return iconFileName;
        }
    }

    public static byte[] IconBytes()
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(IconResourceName))
        {
            if (s == null) return null;
            var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }

    // アイコンのファイルを exe の隣に書き出す（無いときだけ）。前の版のアイコンのファイルは消す
    public static void WriteIconFile(string dir)
    {
        byte[] bytes = IconBytes();
        if (bytes == null) return;
        string path = Path.Combine(dir, IconFileName);
        if (!File.Exists(path)) File.WriteAllBytes(path, bytes);
        foreach (string old in Directory.GetFiles(dir, "HarryMarr*.ico"))
        {
            if (!string.Equals(Path.GetFileName(old), IconFileName, StringComparison.OrdinalIgnoreCase)) { try { File.Delete(old); } catch { } }
        }
    }

    // ショートカットのアイコン: exe の隣のアイコンファイルがあればそれ、無ければ exe の中のアイコン。
    // exe の中のアイコンだけだと、アイコンを変えても Windows が覚えている古い絵のままになる（ファイルの場所が同じため）
    public static string IconFor(string target)
    {
        string ico = Path.Combine(Path.GetDirectoryName(target), IconFileName);
        return File.Exists(ico) ? ico + ",0" : target + ",0";
    }

    public static void Create(string lnkPath, string target)
    {
        object lnk = Open(lnkPath);
        Type lt = lnk.GetType();
        lt.InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { target });
        lt.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(target) });
        lt.InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { IconFor(target) });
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

    // ショートカットがあって、別の場所の exe を指していたり、アイコンが今のものでなかったりしたら、作り直す
    public static bool Repair(string lnkPath, string exePath)
    {
        string current = GetTarget(lnkPath);
        if (current == null) return false;
        bool sameTarget = string.Equals(current, exePath, StringComparison.OrdinalIgnoreCase);
        if (sameTarget && string.Equals(GetIconLocation(lnkPath), IconFor(exePath), StringComparison.OrdinalIgnoreCase)) return false;
        Create(lnkPath, exePath);
        return true;
    }

    static string GetIconLocation(string lnkPath)
    {
        object lnk = Open(lnkPath);
        return (string)lnk.GetType().InvokeMember("IconLocation", BindingFlags.GetProperty, null, lnk, null);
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
