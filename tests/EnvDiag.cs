using System;
using System.IO;
using System.Text;

internal static class EnvDiag
{
    private static int Main(string[] args)
    {
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("cwd=" + Safe(delegate { return Environment.CurrentDirectory; }));
        sb.AppendLine("base=" + Safe(delegate { return AppDomain.CurrentDomain.BaseDirectory; }));
        sb.AppendLine("USERPROFILE=" + Safe(delegate { return Environment.GetEnvironmentVariable("USERPROFILE"); }));
        sb.AppendLine("APPDATA=" + Safe(delegate { return Environment.GetEnvironmentVariable("APPDATA"); }));
        sb.AppendLine("LOCALAPPDATA=" + Safe(delegate { return Environment.GetEnvironmentVariable("LOCALAPPDATA"); }));
        sb.AppendLine("SystemRoot=" + Safe(delegate { return Environment.GetEnvironmentVariable("SystemRoot"); }));
        Environment.SpecialFolder[] folders = new Environment.SpecialFolder[]
        {
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData,
            Environment.SpecialFolder.Windows, Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyDocuments
        };
        foreach (Environment.SpecialFolder folder in folders)
        {
            Environment.SpecialFolder f = folder;
            sb.AppendLine(f.ToString() + "=" + Safe(delegate { return Environment.GetFolderPath(f); }));
        }
        if (args.Length > 0) File.WriteAllText(args[0], sb.ToString(), new UTF8Encoding(false));
        return 0;
    }

    private static string Safe(Func<string> getter)
    {
        try { return getter() ?? "<null>"; }
        catch (Exception ex) { return "ERROR " + ex.GetType().FullName + ": " + ex.Message; }
    }
}
