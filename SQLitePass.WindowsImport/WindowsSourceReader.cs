using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace SQLitePass.WindowsImport;

internal sealed record SourceWindow(IntPtr Handle, int ProcessId, string Title)
    {
        public override string ToString() => Title;
    }

internal sealed record SourceField(AutomationElement Element, int[] RuntimeId, string Label, bool Protected)
    {
        public override string ToString() => Label;
    }

/// <summary>Reads only fields explicitly selected from the chosen visible source window.</summary>
internal static class WindowsSourceReader
{
    internal static IReadOnlyList<SourceWindow> ListWindows(string product)
    {
        var windows = new List<SourceWindow>();
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle)) return true;
            GetWindowThreadProcessId(handle, out uint pid);
            if (pid == 0 || pid == Environment.ProcessId) return true;
            var title = new StringBuilder(1024);
            GetWindowText(handle, title, title.Capacity);
            bool match = title.ToString().Contains(product, StringComparison.OrdinalIgnoreCase);
            if (!match)
            {
                try { using var process = Process.GetProcessById((int)pid); match = process.ProcessName.Contains(product, StringComparison.OrdinalIgnoreCase); }
                catch (ArgumentException) { }
                catch (System.ComponentModel.Win32Exception) { }
                catch (InvalidOperationException) { }
            }
            if (match && title.Length > 0) windows.Add(new SourceWindow(handle, (int)pid, title.ToString()));
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    private static void VerifyWindow(SourceWindow source)
    {
        if (!IsWindowVisible(source.Handle)) throw new InvalidOperationException();
        GetWindowThreadProcessId(source.Handle, out uint pid);
        var title = new StringBuilder(1024);
        GetWindowText(source.Handle, title, title.Capacity);
        if (pid != source.ProcessId || !string.Equals(title.ToString(), source.Title, StringComparison.Ordinal))
            throw new InvalidOperationException();
    }

    internal static IReadOnlyList<SourceField> ListFields(SourceWindow source)
    {
        VerifyWindow(source);
        var root = AutomationElement.FromHandle(source.Handle);
        var condition = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document));
        var elements = root.FindAll(TreeScope.Descendants, condition);
        if (elements.Count > 256) throw new InvalidOperationException();
        var result = new List<SourceField>();
        foreach (AutomationElement element in elements)
        {
            var current = element.Current;
            if (current.ProcessId != source.ProcessId || current.IsOffscreen || !current.IsEnabled) continue;
            bool protectedField = current.IsPassword;
            var bounds = current.BoundingRectangle;
            string label = $"{result.Count + 1}  ({bounds.X:0}, {bounds.Y:0})" + (protectedField ? " *" : "");
            result.Add(new SourceField(element, element.GetRuntimeId(), label, protectedField));
        }
        VerifyWindow(source);
        return result;
    }

    internal static string[] Read(SourceWindow source, IReadOnlyList<SourceField?> selected)
    {
        if (selected.Count > 7 || selected.All(f => f == null) || selected.Any(f => f?.Protected == true) ||
            selected.Where(f => f != null).Select(f => string.Join(",", f!.RuntimeId)).Distinct().Count() != selected.Count(f => f != null))
            throw new InvalidOperationException();
        VerifyWindow(source);
        var root = AutomationElement.FromHandle(source.Handle);
        var result = new string[selected.Count];
        try
        {
            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] is not SourceField field) { result[i] = ""; continue; }
                var current = field.Element.Current;
                if (current.ProcessId != source.ProcessId || current.IsPassword || current.IsOffscreen ||
                    !field.RuntimeId.SequenceEqual(field.Element.GetRuntimeId()) || !IsDescendantOf(field.Element, root))
                    throw new InvalidOperationException();
                string value;
                if (field.Element.TryGetCurrentPattern(ValuePattern.Pattern, out object pattern))
                    value = ((ValuePattern)pattern).Current.Value;
                else if (field.Element.TryGetCurrentPattern(TextPattern.Pattern, out pattern))
                    value = ((TextPattern)pattern).DocumentRange.GetText(65537);
                else throw new InvalidOperationException();
                if (value.Length > 65536) throw new InvalidOperationException();
                result[i] = value;
            }
            VerifyWindow(source);
            return result;
        }
        catch { Array.Clear(result); throw; }
    }

    private static bool IsDescendantOf(AutomationElement element, AutomationElement root)
    {
        var walker = TreeWalker.RawViewWalker;
        AutomationElement? current = element;
        for (int i = 0; i < 64 && current != null; i++)
        {
            if (Automation.Compare(current, root)) return true;
            current = walker.GetParent(current);
        }
        return false;
    }

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr handle, StringBuilder text, int length);
}
