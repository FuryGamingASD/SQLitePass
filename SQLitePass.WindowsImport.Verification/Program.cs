using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using SQLitePass.WindowsImport;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--fixture"))
        {
            var panel = new StackPanel();
            void Add(string id, string value)
            {
                var box = new TextBox { Text = value, Margin = new Thickness(8) };
                AutomationProperties.SetAutomationId(box, id);
                panel.Children.Add(box);
            }
            Add("Title", "Synthetic title");
            Add("UserName", "synthetic-user");
            Add("Password", "synthetic-pass");
            Add("Notes", "synthetic-notes");
            var password = new PasswordBox { Margin = new Thickness(8) };
            AutomationProperties.SetAutomationId(password, "Protected");
            password.Password = "synthetic-protected";
            panel.Children.Add(password);
            var window = new Window { Title = "PassKeeper Synthetic Fixture", Width = 380, Height = 300,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = panel };
            window.ContentRendered += (_, _) => { Console.WriteLine("ready"); Console.Out.Flush(); };
            new Application().Run(window);
            return 0;
        }
        try
        {
            Task.Run(Verify).GetAwaiter().GetResult();
            Console.WriteLine("Windows UI Automation synthetic source verification passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("Windows UI Automation verification failed: " + ex.GetType().Name);
            return 1;
        }
    }

    private static void Verify()
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException();
        using var child = Process.Start(new ProcessStartInfo(exe, "--fixture")
        { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true }) ?? throw new InvalidOperationException();
        try
        {
            if (child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult() != "ready")
                throw new InvalidOperationException();
            var source = WindowsSourceReader.ListWindows("PassKeeper").Single(w => w.ProcessId == child.Id);
            var fields = WindowsSourceReader.ListFields(source);
            SourceField Field(string id) => fields.Single(f => f.Element.Current.AutomationId == id);
            var selected = new[] { Field("Title"), Field("UserName"), Field("Password"), Field("Notes") };
            string[] values = WindowsSourceReader.Read(source, selected);
            try
            {
                if (!values.SequenceEqual(new[] { "Synthetic title", "synthetic-user", "synthetic-pass", "synthetic-notes" }))
                    throw new InvalidOperationException();
            }
            finally { Array.Clear(values); }
            void Reject(Action action)
            {
                try { action(); } catch (InvalidOperationException) { return; }
                throw new InvalidOperationException();
            }
            Reject(() => WindowsSourceReader.Read(source, new[] { Field("Protected") }));
            Reject(() => WindowsSourceReader.Read(source, new[] { Field("Title"), Field("Title") }));
            Reject(() => WindowsSourceReader.Read(source with { Title = "Changed" }, selected));
            Reject(() => WindowsSourceReader.Read(source with { ProcessId = Environment.ProcessId }, selected));
        }
        finally
        {
            if (!child.HasExited) { child.Kill(entireProcessTree: true); child.WaitForExit(); }
        }
    }
}
