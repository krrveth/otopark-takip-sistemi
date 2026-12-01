using System;
using System.IO;
using System.Windows.Forms;

namespace Aractakip;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            AppErrorLog.Write(e.Exception);
            MessageBox.Show(
                "Beklenmeyen bir uygulama hatas� olu�tu. Hata kaydedildi.\n\n" + e.Exception.Message +
                "\n\nAyr�nt� dosyas�: " + AppErrorLog.LogFilePath,
                "Uygulama Hatas�", MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception exception)
                AppErrorLog.Write(exception);
        };
        Application.Run(new Form1());
    }
}

internal static class AppErrorLog
{
    public static string LogFilePath
    {
        get
        {
            string folder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AracTakip", "Logs");
            return Path.Combine(folder, "application.log");
        }
    }

    public static void Write(Exception exception)
    {
        try
        {
            string? folder = Path.GetDirectoryName(LogFilePath);
            if (!string.IsNullOrWhiteSpace(folder))
                Directory.CreateDirectory(folder);
            File.AppendAllText(LogFilePath,
                "\r\n===== " + DateTime.Now.ToString("O") + " =====\r\n" +
                exception + "\r\n", System.Text.Encoding.UTF8);
        }
        catch
        {
            // Log yaz�lamamas� as�l hata ak���n� bozmamal�d�r.
        }
    }
}
