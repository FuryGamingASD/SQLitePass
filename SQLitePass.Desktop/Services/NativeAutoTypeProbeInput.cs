using SQLitePass.Core.Services;

namespace SQLitePass.Desktop.Services;

// Decorates the real native input only in the isolated desktop verification process.
internal sealed class NativeAutoTypeProbeInput(
    IAutoTypeInput inner, Action? afterSet = null, Action? afterPaste = null) : IAutoTypeInput
{
    internal int SuccessfulSets { get; private set; }
    internal int Pastes { get; private set; }
    internal int Clears { get; private set; }
    public IntPtr ForegroundWindow => inner.ForegroundWindow;
    public string WindowTitle(IntPtr window) => inner.WindowTitle(window);
    public uint ProcessId(IntPtr window) => inner.ProcessId(window);
    public void Prepare(IReadOnlyList<AutoTypeStep> steps) => inner.Prepare(steps);
    public int ClipboardPasteProcessingDelayMilliseconds => inner.ClipboardPasteProcessingDelayMilliseconds;
    public bool Activate(IntPtr window) => inner.Activate(window);
    public IntPtr ActivateWindowByTitle(string title) => inner.ActivateWindowByTitle(title);
    public void Beep(int frequency, int durationMilliseconds) => inner.Beep(frequency, durationMilliseconds);
    public void Character(char character) => inner.Character(character);
    public void Key(ushort key) => inner.Key(key);
    public void VirtualKey(ushort key, AutoTypeVirtualKeyFlags flags) => inner.VirtualKey(key, flags);
    public void ModifiedCharacter(char character, AutoTypeModifiers modifiers) => inner.ModifiedCharacter(character, modifiers);
    public void ModifiedKey(ushort key, AutoTypeModifiers modifiers) => inner.ModifiedKey(key, modifiers);

    public void PasteFromClipboard()
    {
        inner.PasteFromClipboard();
        Pastes++;
        afterPaste?.Invoke();
    }

    public IAutoTypeClipboardSession? BeginClipboardTransfer()
    {
        var session = inner.BeginClipboardTransfer();
        return session == null ? null : new ProbeSession(this, session, afterSet);
    }

    private sealed class ProbeSession(
        NativeAutoTypeProbeInput owner, IAutoTypeClipboardSession session, Action? afterSet) : IAutoTypeClipboardSession
    {
        public bool TrySetText(ReadOnlySpan<char> text)
        {
            if (!session.TrySetText(text)) return false;
            owner.SuccessfulSets++;
            afterSet?.Invoke();
            return true;
        }

        public bool IsCurrentTransfer() => session.IsCurrentTransfer();
        public void ClearTransient()
        {
            session.ClearTransient();
            owner.Clears++;
        }
        public void Dispose() => session.Dispose();
    }
}
