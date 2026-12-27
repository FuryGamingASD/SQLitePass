using System.Globalization;
using System.Text;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.Desktop.Services;

namespace SQLitePass.Tests;

public class AutoTypeTests
{
    [Theory]
    [InlineData(12u, true)]
    [InlineData(14u, true)]
    [InlineData(28u, true)]
    [InlineData(4u, false)]
    [InlineData(44u, false)]
    public void X11GlobalAutoTypeHotkeyAcceptsOnlyControlAltWithLockBits(uint state, bool expected) =>
        Assert.Equal(expected, X11GlobalAutoTypeHotkey.IsExpectedState(state));

    private sealed class FakeInput : IAutoTypeInput
    {
        public IntPtr ForegroundWindow { get; set; } = new(123);
        public string Title { get; set; } = "Controlled test target";
        public uint CurrentProcessId { get; set; } = 1234;
        public string WindowTitle(IntPtr window) => Title;
        public bool ActivationSucceeds { get; set; } = true;
        public bool LoseFocusAfterCharacter { get; set; }
        public bool LoseFocusAfterKey { get; set; }
        public bool LoseFocusAfterVirtualKeyDown { get; set; }
        public bool ChangeProcessAfterCharacter { get; set; }
        public bool ReplaceClipboardAfterPaste { get; set; }
        public bool ChangeTitleOnActivate { get; set; }
        public bool AppActivationSucceeds { get; set; } = true;
        public int ActivationCount { get; private set; }
        public int PasteCount { get; private set; }
        public List<string> ActivatedWindowTitles { get; } = [];
        public List<(int Frequency, int Duration)> Beeps { get; } = [];
        public List<char> Characters { get; } = [];
        public List<ushort> Keys { get; } = [];
        public List<(ushort Key, AutoTypeVirtualKeyFlags Flags)> VirtualKeys { get; } = [];
        public List<(string Value, AutoTypeModifiers Modifiers)> ModifiedEvents { get; } = [];
        public FakeClipboard? Clipboard { get; set; }
        public StringBuilder SimulatedText { get; } = new();
        public int SimulatedCaret { get; private set; }
        public IReadOnlyList<AutoTypeStep>? PreparedSteps { get; private set; }
        public AutoTypeStep[] PreparedSnapshot { get; private set; } = [];
        public string[] PreparedTexts { get; private set; } = [];
        public uint ProcessId(IntPtr window) => CurrentProcessId;
        public IAutoTypeClipboardSession? BeginClipboardTransfer() => Clipboard;
        public void Prepare(IReadOnlyList<AutoTypeStep> steps)
        {
            PreparedSteps = steps;
            PreparedSnapshot = steps.ToArray();
            PreparedTexts = steps.Select(step => step.Text).ToArray();
        }
        public bool Activate(IntPtr window)
        {
            ActivationCount++;
            if (ChangeTitleOnActivate) Title = "Reused target title";
            return ActivationSucceeds;
        }
        public IntPtr ActivateWindowByTitle(string title)
        {
            ActivatedWindowTitles.Add(title);
            if (!AppActivationSucceeds) return IntPtr.Zero;
            ForegroundWindow = new(789);
            Title = title;
            CurrentProcessId = 7890;
            return ForegroundWindow;
        }
        public void Beep(int frequency, int durationMilliseconds) => Beeps.Add((frequency, durationMilliseconds));
        public void Character(char character)
        {
            Characters.Add(character);
            SimulatedText.Insert(SimulatedCaret++, character);
            if (LoseFocusAfterCharacter) ForegroundWindow = new(456);
            if (ChangeProcessAfterCharacter) CurrentProcessId++;
        }
        public void Key(ushort key)
        {
            Keys.Add(key);
            if (key == AutoTypeService.LeftKey) SimulatedCaret = Math.Max(0, SimulatedCaret - 1);
            else if (key == AutoTypeService.RightKey) SimulatedCaret = Math.Min(SimulatedText.Length, SimulatedCaret + 1);
            if (LoseFocusAfterKey) ForegroundWindow = new(456);
        }
        public void VirtualKey(ushort key, AutoTypeVirtualKeyFlags flags)
        {
            VirtualKeys.Add((key, flags));
            if ((flags & AutoTypeVirtualKeyFlags.KeyDown) != 0 && LoseFocusAfterVirtualKeyDown)
                ForegroundWindow = new(456);
        }
        public void ModifiedCharacter(char character, AutoTypeModifiers modifiers)
        {
            ModifiedEvents.Add((character.ToString(), modifiers));
            Character(character);
        }
        public void ModifiedKey(ushort key, AutoTypeModifiers modifiers)
        {
            ModifiedEvents.Add((key.ToString(CultureInfo.InvariantCulture), modifiers));
            Key(key);
        }
        public void PasteFromClipboard()
        {
            PasteCount++;
            string value = Clipboard?.CurrentText ?? throw new InvalidOperationException("Clipboard was not prepared.");
            SimulatedText.Insert(SimulatedCaret, value);
            SimulatedCaret += value.Length;
            if (ReplaceClipboardAfterPaste) Clipboard?.ReplaceExternally("external clipboard");
        }
    }

    private sealed class FakeClipboard(string originalText) : IAutoTypeClipboardSession
    {
        public string OriginalText { get; } = originalText;
        public string CurrentText { get; private set; } = string.Empty;
        public bool AllowSet { get; set; } = true;
        public bool ReplaceAfterSet { get; set; }
        public bool LeaseCurrent { get; private set; } = true;
        public bool Disposed { get; private set; }
        public int ClearCount { get; private set; }
        public List<string> Transfers { get; } = [];
        public bool TrySetText(ReadOnlySpan<char> text)
        {
            if (!AllowSet) return false;
            CurrentText = new string(text);
            Transfers.Add(CurrentText);
            if (ReplaceAfterSet) { CurrentText = "external clipboard"; LeaseCurrent = false; }
            return true;
        }
        public bool IsCurrentTransfer() => LeaseCurrent;
        public void ClearTransient() { if (LeaseCurrent) { CurrentText = string.Empty; ClearCount++; } }
        public void ReplaceExternally(string text) { CurrentText = text; LeaseCurrent = false; }
        public void Dispose() { if (LeaseCurrent) CurrentText = OriginalText; Disposed = true; }
    }

    [Fact]
    public async Task ZeroTargetNeverTypesIntoForegroundWindow()
    {
        var input = new FakeInput();
        await Assert.ThrowsAsync<InvalidOperationException>(() => AutoTypeService.ExecuteAutoTypeAsync(new PwEntry { Password = "synthetic" }, IntPtr.Zero, 0, input: input));
        Assert.Empty(input.Characters); Assert.Empty(input.Keys);
    }
    [Fact]
    public async Task DisabledEntryNeverTypes()
    {
        var input = new FakeInput();
        await Assert.ThrowsAsync<InvalidOperationException>(() => AutoTypeService.ExecuteAutoTypeAsync(new PwEntry { AutoTypeEnabled = false }, new(123), 0, input: input));
        Assert.Empty(input.Characters);
    }
    [Fact]
    public async Task FocusLossStopsBeforeRemainingCredentials()
    {
        var input = new FakeInput { LoseFocusAfterCharacter = true };
        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(new PwEntry { UserName = "alice", Password = "synthetic" }, new(123), 0, input: input));
        Assert.Equal(new[] { 'a' }, input.Characters); Assert.Empty(input.Keys);
        AssertAutoTypeStepsCleared(input);
    }
    [Fact]
    public async Task ProcessChangeAfterInputStopsImmediately()
    {
        var input = new FakeInput { ChangeProcessAfterCharacter = true };
        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { UserName = "alice", Password = "synthetic" }, new(123), 0, input: input));
        Assert.Equal(new[] { 'a' }, input.Characters); Assert.Empty(input.Keys);
    }

    [Fact]
    public async Task TwoChannelAutoTypeReconstructsTextAndRestoresPreviousClipboard()
    {
        var input = new FakeInput { Clipboard = new FakeClipboard("user clipboard"), Title = "Target" };
        const string text = "mymail@myprovider.com";
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeSequence = text,
            AutoTypeDataTransferObfuscation = 1
        }, new(123), 0, input: input);

        Assert.Equal(text, input.SimulatedText.ToString());
        Assert.Single(input.Clipboard!.Transfers);
        Assert.NotEqual(text, input.Clipboard.Transfers[0]);
        Assert.Equal("user clipboard", input.Clipboard.CurrentText);
        Assert.Equal(1, input.Clipboard.ClearCount);
        Assert.True(input.Clipboard.Disposed);
    }

    [Fact]
    public async Task TwoChannelAutoTypeUsesAStableSplitAndKeepsUnsafeTextOnTheKeyboardChannel()
    {
        static async Task<(string Split, string Typed)> Run(string text)
        {
            var input = new FakeInput { Clipboard = new FakeClipboard("original") };
            await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
            {
                AutoTypeSequence = text,
                AutoTypeDataTransferObfuscation = 1
            }, new(123), 0, input: input);
            Assert.Equal(text, input.SimulatedText.ToString());
            Assert.All(input.Clipboard!.Transfers, transfer =>
            {
                Assert.DoesNotContain(' ', transfer);
                Assert.DoesNotContain('+', transfer);
            });
            return (string.Join("|", input.Clipboard.Transfers), new string(input.Characters.ToArray()));
        }

        var first = await Run("mymail@myprovider.com");
        var repeated = await Run("mymail@myprovider.com");
        Assert.Equal(first, repeated);

        var withUnsafeCharacters = new FakeInput { Clipboard = new FakeClipboard("original") };
        const string mixed = "ab c+de";
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeSequence = mixed,
            AutoTypeDataTransferObfuscation = 1
        }, new(123), 0, input: withUnsafeCharacters);
        Assert.Equal(mixed, withUnsafeCharacters.SimulatedText.ToString());
        Assert.DoesNotContain(' ', withUnsafeCharacters.Clipboard!.Transfers.SelectMany(value => value));
        Assert.DoesNotContain('+', withUnsafeCharacters.Clipboard.Transfers.SelectMany(value => value));

        var supplementary = new FakeInput { Clipboard = new FakeClipboard("original") };
        const string unicode = "alpha🙂beta";
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeSequence = unicode,
            AutoTypeDataTransferObfuscation = 1
        }, new(123), 0, input: supplementary);
        Assert.Equal(unicode, supplementary.SimulatedText.ToString());
        Assert.DoesNotContain(supplementary.Clipboard!.Transfers.SelectMany(value => value), char.IsSurrogate);
    }

    [Fact]
    public async Task TwoChannelAutoTypeFallsBackWhenClipboardIsUnavailableAndStillRestoresOnAbort()
    {
        var unavailable = new FakeInput { Clipboard = new FakeClipboard("original") { AllowSet = false } };
        const string text = "synthetic-password";
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeSequence = text,
            AutoTypeDataTransferObfuscation = 1
        }, new(123), 0, input: unavailable);
        Assert.Equal(text, unavailable.SimulatedText.ToString());
        Assert.Empty(unavailable.Clipboard!.Transfers);
        Assert.Equal("original", unavailable.Clipboard.CurrentText);
        Assert.Equal(0, unavailable.Clipboard.ClearCount);

        var aborting = new FakeInput { Clipboard = new FakeClipboard("original"), LoseFocusAfterKey = true };
        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeSequence = text,
            AutoTypeDataTransferObfuscation = 1
        }, new(123), 0, input: aborting));
        Assert.Equal("original", aborting.Clipboard!.CurrentText);
        Assert.True(aborting.Clipboard.Disposed);
    }
    [Fact]
    public async Task TwoChannelAutoTypeFallsBackWhenClipboardLeaseChangesBeforePaste()
    {
        var input = new FakeInput { Clipboard = new FakeClipboard("original") { ReplaceAfterSet = true } };
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeSequence = "SyntheticSafeText", AutoTypeDataTransferObfuscation = 1
        }, new(123), 0, input: input);
        Assert.Equal("SyntheticSafeText", input.SimulatedText.ToString());
        Assert.Equal(0, input.PasteCount);
        Assert.Equal("external clipboard", input.Clipboard!.CurrentText);
        Assert.Equal(0, input.Clipboard.ClearCount);
        Assert.True(input.Clipboard.Disposed);
    }

    [Fact]
    public async Task TwoChannelAutoTypeStopsWhenClipboardLeaseChangesDuringPaste()
    {
        var input = new FakeInput
        {
            Clipboard = new FakeClipboard("original"), ReplaceClipboardAfterPaste = true
        };
        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeSequence = "SyntheticSafeText", AutoTypeDataTransferObfuscation = 1
        }, new(123), 0, input: input));
        Assert.Equal(1, input.PasteCount);
        Assert.NotEqual("SyntheticSafeText", input.SimulatedText.ToString());
        Assert.Equal("external clipboard", input.Clipboard!.CurrentText);
        Assert.Equal(0, input.Clipboard.ClearCount);
        Assert.True(input.Clipboard.Disposed);
    }

    [Fact]
    public async Task ReusedWindowHandleWithDifferentProcessIsRejectedBeforeActivation()
    {
        var input = new FakeInput { CurrentProcessId = 5678 };
        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { Password = "synthetic" }, new(123), 0, input: input, expectedProcessId: 1234));
        Assert.Equal(0, input.ActivationCount); Assert.Empty(input.Characters);
    }
    [Fact]
    public async Task FocusLossAfterFinalCharacterStillCancels()
    {
        var input = new FakeInput { LoseFocusAfterCharacter = true };
        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { AutoTypeSequence = "x" }, new(123), 0, input: input));
        Assert.Equal(new[] { 'x' }, input.Characters);
    }
    [Fact]
    public async Task FocusLossAfterKeyStopsBeforeFollowingText()
    {
        var input = new FakeInput { LoseFocusAfterKey = true };
        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { AutoTypeSequence = "{TAB}x" }, new(123), 0, input: input));
        Assert.Equal(new ushort[] { 9 }, input.Keys); Assert.Empty(input.Characters);
    }
    [Fact]
    public async Task FocusLossAfterFinalKeyStillCancels()
    {
        var input = new FakeInput { LoseFocusAfterKey = true };
        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { AutoTypeSequence = "{TAB}" }, new(123), 0, input: input));
        Assert.Equal(new ushort[] { 9 }, input.Keys);
    }
    [Fact]
    public async Task TitleChangeDuringActivationIsRejected()
    {
        var input = new FakeInput { ChangeTitleOnActivate = true };
        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { Password = "synthetic" }, new(123), 0, input: input));
        Assert.Empty(input.Characters);
    }
    [Fact]
    public async Task WindowAssociationsUseFirstMatchAndKeepTheDefaultForOtherWindows()
    {
        var entry = new PwEntry { UserName = "alice", Password = "synthetic", AutoTypeSequence = "{USERNAME}" };
        entry.AutoTypeAssociations.Add(new() { Window = "Sign in*Browser", Sequence = "{PASSWORD}" });
        entry.AutoTypeAssociations.Add(new() { Window = "//Browser$//", Sequence = "{USERNAME}{ENTER}" });
        AutoTypeService.ValidateSequence(entry);
        Assert.Equal("{PASSWORD}", AutoTypeService.ResolveSequence(entry, "Sign in to account - Browser"));
        Assert.Equal("{USERNAME}{ENTER}", AutoTypeService.ResolveSequence(entry, "Other - Browser"));
        Assert.Equal("{USERNAME}", AutoTypeService.ResolveSequence(entry, "Other application"));
        var input = new FakeInput { Title = "Sign in to account - Browser" };
        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input);
        Assert.Equal("synthetic", new string(input.Characters.ToArray()));
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public void WindowAssociationPlaceholdersExpandEntryAndGroupValues()
    {
        var entry = new PwEntry
        {
            Title = "Portal",
            UserName = "alice",
            Password = "synthetic-password",
            Url = "https://blue.example/login",
            AutoTypeSequence = "{USERNAME}"
        };
        entry.CustomFields.Add(new PwCustomField { Key = "tenant", Value = "blue", IsProtected = true });
        entry.AutoTypeAssociations.Add(new()
        {
            Window = "*{USERNAME}@{S:tenant}.example - {TITLE} - {GROUP_PATH}*",
            Sequence = "{PASSWORD}"
        });

        AutoTypeService.ValidateSequence(entry);
        Assert.Equal("{PASSWORD}", AutoTypeService.ResolveSequence(entry,
            "alice@blue.example - Portal - Accounts.Bank", inheritedGroupSequence: null, groupNotes: "instructions", groupName: "Bank",
            groupPath: "Accounts.Bank"));
        Assert.Equal("{USERNAME}", AutoTypeService.ResolveSequence(entry,
            "alice@blue.example - Portal - Accounts.Bank", inheritedGroupSequence: null, groupNotes: "instructions", groupName: "Group",
            groupPath: "Other.Group"));

        var missingCustomField = new PwEntry { AutoTypeSequence = "{USERNAME}" };
        missingCustomField.AutoTypeAssociations.Add(new() { Window = "{S:missing}", Sequence = "{PASSWORD}" });
        AutoTypeService.ValidateSequence(missingCustomField);
        Assert.Equal("{USERNAME}", AutoTypeService.ResolveSequence(missingCustomField, "any window"));
    }

    [Fact]
    public void TextTransformationsCompileNestedEntryValuesAndWindowFilters()
    {
        var entry = new PwEntry
        {
            UserName = "Alice Smith+",
            AutoTypeSequence = "{T-CONV:/{USERNAME}/Uri/}|{T-CONV:/{USERNAME}/Base64/}|{T-CONV:/{USERNAME}/Hex/}|{T-CONV:/{USERNAME}/Upper/}|{T-CONV:/{USERNAME}/Lower/}|{T-CONV:/Alice%20Smith%2B/Uri-Dec/}|{T-REPLACE-RX:!{USERNAME}!\\s+!_!}"
        };
        entry.AutoTypeAssociations.Add(new()
        {
            Window = "*{T-REPLACE-RX:!{USERNAME}!\\s+!_!}*",
            Sequence = "{TAB}{USERNAME}"
        });

        IReadOnlyList<AutoTypeStep> steps = AutoTypeService.Parse(entry);
        try
        {
            Assert.Equal("Alice%20Smith%2B|QWxpY2UgU21pdGgr|416C69636520536D6974682B|ALICE SMITH+|alice smith+|Alice Smith+|Alice_Smith+",
                string.Concat(steps.Select(step => step.Text)));
            Assert.Equal("{TAB}{USERNAME}", AutoTypeService.ResolveSequence(entry, "Alice_Smith+ - Browser"));
        }

        finally { foreach (var step in steps) step.ClearSensitiveText(); }
    }

    [Fact]
    public void KeePassCommentPlaceholderIsRemovedFromSequencesAndWindowFilters()
    {
        var entry = new PwEntry
        {
            Title = "Portal",
            UserName = "alice",
            AutoTypeSequence = "{C:documented by KeePass}{USERNAME}{C:}{ENTER}"
        };

        IReadOnlyList<AutoTypeStep> steps = AutoTypeService.Parse(entry);

        Assert.Equal(["alice", ""], steps.Select(step => step.Text).ToArray());
        Assert.Equal((ushort)0x0D, steps[1].Key);
        Assert.Equal("Portal", AutoTypeService.ExpandWindowPattern(
            "{C:ignore this}{TITLE}", entry, null, null, null,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void MalformedKeePassCommentPlaceholderFailsValidation()
    {
        var entry = new PwEntry { AutoTypeSequence = "{C:unterminated" };

        Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(entry));
    }

    [Fact]
    public void KeePassSystemEnvironmentPlaceholdersExpandWithoutVaultSecrets()
    {
        var entry = new PwEntry
        {
            AutoTypeSequence = "{APPDIR}|{ENV_DIRSEP}|{ENV_PROGRAMFILES_X86}"
        };

        IReadOnlyList<AutoTypeStep> steps = AutoTypeService.Parse(entry);

        string expectedProgramFilesX86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)") ??
            Environment.GetEnvironmentVariable("ProgramFiles") ?? string.Empty;
        Assert.Equal(
            $"{AppContext.BaseDirectory}|{Path.DirectorySeparatorChar}|{expectedProgramFilesX86}",
            string.Concat(steps.Select(step => step.Text)));
        Assert.Equal(Path.DirectorySeparatorChar.ToString(), AutoTypeService.ExpandWindowPattern(
            "{ENV_DIRSEP}", entry, null, null, null,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
        Assert.Equal(AppContext.BaseDirectory, AutoTypeService.ExpandUrlTemplate(
            "{APPDIR}", entry, DateTimeOffset.UnixEpoch, null, null, null, null));
    }

    [Fact]
    public void KeePassAdditionalEnvironmentPlaceholdersUseBoundedLocalContext()
    {
        var entry = new PwEntry
        {
            AutoTypeSequence = "{ENV_APPDATA}|{ENV_LOCALAPPDATA}|{ENV_PROGRAMFILES}|{ENV_USERPROFILE}|{ENV_WINDIR}"
        };

        IReadOnlyList<AutoTypeStep> steps = AutoTypeService.Parse(entry);

        string expected = string.Join('|',
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetEnvironmentVariable("WINDIR") ?? Environment.GetEnvironmentVariable("windir") ?? string.Empty);
        Assert.Equal(expected, string.Concat(steps.Select(step => step.Text)));
        Assert.Equal(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), AutoTypeService.ExpandWindowPattern(
            "{ENV_USERPROFILE}", entry, null, null, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void KeePassBrowserPathPlaceholdersUseOnlyBoundedLocalResolution()
    {
        var entry = new PwEntry
        {
            AutoTypeSequence = "{EDGE}|{FIREFOX}|{GOOGLECHROME}|{INTERNETEXPLORER}|{OPERA}|{SAFARI}"
        };

        string[] values = string.Concat(AutoTypeService.Parse(entry).Select(step => step.Text)).Split('|');

        Assert.Equal(6, values.Length);
        foreach (string value in values)
        {
            if (value.Length == 0) continue;
            Assert.True(Path.IsPathFullyQualified(value));
            Assert.True(File.Exists(value));
            Assert.InRange(value.Length, 1, 4096);
        }
        Assert.Equal(values[0], AutoTypeService.ExpandWindowPattern(
            "{EDGE}", entry, null, null, null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void KeePassDatabasePlaceholdersUseTransientAuthenticatedContextOnly()
    {
        string databasePath = Path.Combine("C:\\Vaults", "Personal.vault.db");
        var entry = new PwEntry
        {
            SourceDatabasePath = databasePath,
            AutoTypeSequence = "{DB_PATH}|{DB_DIR}|{DB_NAME}|{DB_BASENAME}|{DB_EXT}"
        };

        IReadOnlyList<AutoTypeStep> steps = AutoTypeService.Parse(entry);

        Assert.Equal(
            string.Join('|', databasePath, Path.GetDirectoryName(databasePath), Path.GetFileName(databasePath),
                Path.GetFileNameWithoutExtension(databasePath), Path.GetExtension(databasePath)),
            string.Concat(steps.Select(step => step.Text)));
        Assert.Equal(string.Empty, AutoTypeService.ExpandWindowPattern(
            "{DB_NAME}", new PwEntry(), null, null, null,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void KeePassNewPasswordUsesConfiguredProfileOncePerSequence()
    {
        var entry = new PwEntry { AutoTypeSequence = "{NEWPASSWORD:/Named/}|{NEWPASSWORD:/Named/}" };
        var profiles = new[]
        {
            new PasswordGeneratorProfile
            {
                Name = "Named",
                Options = new PasswordGeneratorOptions { UsePattern = true, Pattern = @"\X\Y\Z" }
            }
        };

        IReadOnlyList<AutoTypeStep> steps = AutoTypeService.Parse(entry, null, null, null, profiles);

        Assert.Equal("XYZ|XYZ", string.Concat(steps.Select(step => step.Text)));
    }

    [Fact]
    public void KeePassNewPasswordSupportsDefaultAndPatternProfiles()
    {
        var entry = new PwEntry { AutoTypeSequence = "{NEWPASSWORD}" };
        var profiles = new[]
        {
            new PasswordGeneratorProfile
            {
                Name = "Default",
                UseForNewEntries = true,
                Options = new PasswordGeneratorOptions { UsePattern = true, Pattern = @"\D\E\F" }
            }
        };

        IReadOnlyList<AutoTypeStep> steps = AutoTypeService.Parse(entry, null, null, null, profiles);

        Assert.Equal("DEF", steps[0].Text);

        entry.AutoTypeSequence = "{NEWPASSWORD:/#/\\A\\B/}";
        steps = AutoTypeService.Parse(entry, null, null, null, profiles);
        Assert.Equal("AB", steps[0].Text);

        entry.AutoTypeSequence = "{NEWPASSWORD:/Missing/}";
        steps = AutoTypeService.Parse(entry, null, null, null, profiles);
        Assert.Equal("DEF", steps[0].Text);
    }

    [Fact]
    public void MalformedKeePassNewPasswordIsRejectedAsInputValidation()
    {
        var entry = new PwEntry { AutoTypeSequence = "{NEWPASSWORD:/#/AB/unknown/}" };

        Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.Parse(entry));
    }

    [Fact]
    public void TextTransformationValidationAndEnvironmentExpansionAreBounded()
    {
        var entry = new PwEntry { AutoTypeSequence = "{T-CONV:/{USERNAME}/Unknown/}" };
        Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(entry));
        entry.AutoTypeSequence = "{T-REPLACE-RX:/name/(/x/}";
        Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(entry));

        string expanded = AutoTypeService.ExpandEnvironmentVariables("%ROOT%/bin;%MISSING%;%20", name =>
            string.Equals(name, "ROOT", StringComparison.OrdinalIgnoreCase) ? "C:\\SQLitePass" : null);
        Assert.Equal("C:\\SQLitePass/bin;%MISSING%;%20", expanded);
        Assert.Throws<InvalidDataException>(() => AutoTypeService.ExpandEnvironmentVariables("%ROOT%", _ => new string('x', 4097)));

        var existingVariable = Environment.GetEnvironmentVariables().Cast<System.Collections.DictionaryEntry>()
            .FirstOrDefault(pair => pair.Key is string { Length: > 0 and <= 256 } &&
                pair.Value is string { Length: > 0 and <= 4096 });
        if (existingVariable.Key is string variableName && existingVariable.Value is string variableValue)
        {
            var environmentEntry = new PwEntry { AutoTypeSequence = $"%{variableName}%" };
            IReadOnlyList<AutoTypeStep> steps = AutoTypeService.Parse(environmentEntry);
            Assert.Equal(variableValue, string.Concat(steps.Select(step => step.Text)));
            foreach (var step in steps) step.ClearSensitiveText();
        }
    }

    [Fact]
    public async Task KeePassFieldReferencesResolveAcrossEntriesAndInsideTransformations()
    {
        var source = new PwEntry
        {
            Id = Guid.Parse("46c9b1ff-bd4a-4cb4-bb26-0c6190bad20c"),
            Title = "Master Account",
            UserName = "master-user",
            Password = "master-password"
        };
        var second = new PwEntry
        {
            Title = "Application",
            UserName = "{REF:U@T:Master \"Account\" -Backup}",
            Password = "application-password"
        };
        second.CustomFields.Add(new PwCustomField { Key = "lookup-key", Value = "custom value", IsProtected = true });
        var duplicate = new PwEntry { Title = "Master Account Backup", UserName = "wrong-user", Password = "wrong-password" };
        var current = new PwEntry
        {
            AutoTypeSequence = "{REF:U@T:Application}|{REF:P@O:lookup-key}|{REF:I@T:Master Account}|" +
                "{T-CONV:/{REF:U@T:Master Account}/Upper/}"
        };
        PwEntry[] entries = [source, second, duplicate, current];
        AutoTypeReferenceTarget? Resolve(char field, string expression)
        {
            EntrySearchFields searchFields = field switch
            {
                'T' => EntrySearchFields.Title,
                'U' => EntrySearchFields.UserName,
                'P' => EntrySearchFields.Password,
                'A' => EntrySearchFields.Url,
                'N' => EntrySearchFields.Notes,
                'I' => EntrySearchFields.Title,
                'O' => EntrySearchFields.CustomNames | EntrySearchFields.CustomValues | EntrySearchFields.ProtectedCustomValues,
                _ => throw new InvalidDataException()
            };
            var matcher = new EntrySearchMatcher(expression, new EntrySearchOptions(Fields: searchFields));
            foreach (var candidate in entries)
            {
                var matchEntry = candidate;
                if (field == 'I')
                    matchEntry = new PwEntry { Title = Convert.ToHexString(candidate.Id.ToByteArray()) };
                if (!matcher.Matches(matchEntry)) continue;
                return new AutoTypeReferenceTarget(candidate.DeepClone(), string.Empty, string.Empty, string.Empty);
            }
            return null;
        }

        using var plan = AutoTypeService.CreateExecutionPlan(current, "Application", null,
            string.Empty, string.Empty, string.Empty, Resolve);
        Assert.Equal("master-user|application-password|FFB1C9464ABDB44CBB260C6190BAD20C|MASTER-USER",
            string.Concat(plan.Steps.Select(step => step.Text)));
        Assert.DoesNotContain(plan.Steps, step => step.Key != 0);

        var input = new FakeInput { Title = "Application" };
        await AutoTypeService.ExecuteAutoTypeAsync(plan, new(123), 0, input: input);
        Assert.Equal("master-user|application-password|FFB1C9464ABDB44CBB260C6190BAD20C|MASTER-USER",
            new string(input.Characters.ToArray()));
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public void KeePassFieldReferencesValidateSyntaxAndRejectCyclesOrUnresolvedRuntimeTargets()
    {
        var valid = new PwEntry { AutoTypeSequence = "{REF:P@I:FFB1C9464ABDB44CBB260C6190BAD20C}" };
        AutoTypeService.ValidateSequence(valid);
        Assert.Throws<AutoTypeReferenceException>(() => AutoTypeService.Parse(valid));

        valid.AutoTypeSequence = "{REF:O@T:entry}";
        Assert.Throws<AutoTypeReferenceException>(() => AutoTypeService.ValidateSequence(valid));
        valid.AutoTypeSequence = "{REF:P@Z:entry}";
        Assert.Throws<AutoTypeReferenceException>(() => AutoTypeService.ValidateSequence(valid));
        valid.AutoTypeSequence = "{REF:P:T:entry}";
        Assert.Throws<AutoTypeReferenceException>(() => AutoTypeService.ValidateSequence(valid));

        var first = new PwEntry { Title = "First", UserName = "{REF:U@T:Second}" };
        var second = new PwEntry { Title = "Second", UserName = "{REF:U@T:First}" };
        var current = new PwEntry { AutoTypeSequence = "{REF:U@T:First}" };
        PwEntry[] entries = [first, second];
        AutoTypeReferenceTarget? Resolve(char field, string expression)
        {
            PwEntry? match = entries.FirstOrDefault(entry => entry.Title.Contains(expression, StringComparison.OrdinalIgnoreCase));
            return match == null ? null : new AutoTypeReferenceTarget(match.DeepClone(), string.Empty, string.Empty, string.Empty);
        }
        Assert.Throws<AutoTypeReferenceException>(() => AutoTypeService.CreateExecutionPlan(current, "target", null,
            string.Empty, string.Empty, string.Empty, Resolve));
    }

    [Fact]
    public async Task EmptyEntrySequenceUsesInheritedGroupDefaultAndAssociationsStillWin()
    {
        var entry = new PwEntry { UserName = "alice", Password = "synthetic", AutoTypeSequence = "" };
        Assert.Equal("{USERNAME}{ENTER}", AutoTypeService.ResolveSequence(entry, "Login", "{USERNAME}{ENTER}"));
        entry.AutoTypeAssociations.Add(new() { Window = "Login", Sequence = "{PASSWORD}" });
        Assert.Equal("{PASSWORD}", AutoTypeService.ResolveSequence(entry, "Login", "{USERNAME}{ENTER}"));

        var input = new FakeInput { Title = "Other window" };
        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input,
            inheritedGroupSequence: "{USERNAME}{ENTER}");
        Assert.Equal("alice", new string(input.Characters.ToArray()));
        Assert.Equal(new ushort[] { 13 }, input.Keys);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public void WindowAssociationsRejectUnsupportedPatternsAndSequences()
    {
        var entry = new PwEntry { AutoTypeSequence = "{USERNAME}" };
        entry.AutoTypeAssociations.Add(new() { Window = "{TITLE}", Sequence = "{PASSWORD}" });
        AutoTypeService.ValidateSequence(entry);
        entry.AutoTypeAssociations[0].Window = "//(?=login)//";
        Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(entry));
        entry.AutoTypeAssociations[0].Window = "Login*";
        entry.AutoTypeAssociations[0].Sequence = "{UNKNOWN}";
        Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(entry));
    }

    [Fact]
    public void WindowAssociationEditorValidationChecksDraftSequencesWithoutReplacingStoredAssociations()
    {
        var entry = new PwEntry { AutoTypeSequence = "{USERNAME}" };
        entry.AutoTypeAssociations.Add(new() { Window = "Login", Sequence = "{PASSWORD}" });
        var draft = new List<AutoTypeWindowAssociation> { new() { Window = "Portal", Sequence = "{UNKNOWN}" } };

        Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateWindowAssociations(entry, draft));
        Assert.Equal("Login", Assert.Single(entry.AutoTypeAssociations).Window);
        Assert.Equal("{PASSWORD}", entry.AutoTypeAssociations[0].Sequence);
        AutoTypeService.ValidateWindowAssociations(entry,
            [new AutoTypeWindowAssociation { Window = "Portal", Sequence = "{PASSWORD}" }]);
    }

    [Fact]
    public async Task PasswordBracesAreLiteralCharacters()
    {
        var input = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry { Password = "{TAB}", AutoTypeSequence = "{PASSWORD}" }, new(123), 0, input: input);
        Assert.Equal("{TAB}", new string(input.Characters.ToArray())); Assert.Empty(input.Keys);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task AutoTypeParserPreservesCaseInsensitiveCustomFieldsAndDelayTokens()
    {
        var input = new FakeInput();
        var entry = new PwEntry
        {
            AutoTypeEnabled = true,
            UserName = "alice",
            Password = "synthetic-password",
            AutoTypeSequence = "head{uSeRnAmE}{TAB}{S:token}{DELAY 1}{PASSWORD}tail"
        };
        entry.CustomFields.Add(new PwCustomField { Key = "Token", Value = "synthetic-token" });

        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input);

        Assert.Equal("headalicesynthetic-tokensynthetic-passwordtail", new string(input.Characters.ToArray()));
        Assert.Equal(new ushort[] { 9 }, input.Keys);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task KeePassEnterAliasSendsEnterAndEscapedTildeRemainsText()
    {
        var input = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeUseKeePassEnterAlias = true, AutoTypeSequence = "a~{~}b~"
        }, new(123), 0, input: input);
        Assert.Equal("a~b", new string(input.Characters.ToArray()));
        Assert.Equal(new ushort[] { 13, 13 }, input.Keys);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task EnterAliasIsIndependentOfModifiersAndNeverExpandsInsideFields()
    {
        var input = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeUseKeePassEnterAlias = true, AutoTypeUseKeePassModifiers = true,
            AutoTypeSequence = "^~{USERNAME}", UserName = "a~b"
        }, new(123), 0, input: input);
        Assert.Equal(("13", AutoTypeModifiers.Control), Assert.Single(input.ModifiedEvents));
        Assert.Equal("a~b", new string(input.Characters.ToArray()));
        Assert.Equal(new ushort[] { 13 }, input.Keys);
    }

    [Fact]
    public async Task LegacyTildesRemainLiteralAndExportEscapesOnlyLegacySyntax()
    {
        var input = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeUseKeePassModifiers = true, AutoTypeSequence = "~{~}^a"
        }, new(123), 0, input: input);
        Assert.Equal("~~a", new string(input.Characters.ToArray()));
        Assert.Empty(input.Keys);
        Assert.Equal("{~}{~}^a", AutoTypeService.EscapeLegacyKeysForKeePass("~{~}^a", true, false));
        Assert.Equal("{+}a~{~}", AutoTypeService.EscapeLegacyKeysForKeePass("+a~{~}", false, true));
        var stored = new PwEntry { AutoTypeUseKeePassEnterAlias = true };
        Assert.True(EntrySerialization.Deserialize(EntrySerialization.Serialize(stored)).AutoTypeUseKeePassEnterAlias);
        Assert.False(System.Text.Json.JsonSerializer.Deserialize<PwEntry>("{\"AutoTypeSequence\":\"~\"}")!.AutoTypeUseKeePassEnterAlias);
    }

    [Fact]
    public async Task KeePassModifiersApplyToKeysGroupsAndLiteralEscapes()
    {
        var entry = new PwEntry
        {
            AutoTypeUseKeePassModifiers = true,
            AutoTypeSequence = "^a%{TAB}+({F1}x^y){+}{^}{%}{~}"
        };
        var input = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input);
        Assert.Equal(new[]
        {
            ("a", AutoTypeModifiers.Control), ("9", AutoTypeModifiers.Alt),
            ("112", AutoTypeModifiers.Shift), ("x", AutoTypeModifiers.Shift),
            ("y", AutoTypeModifiers.Shift | AutoTypeModifiers.Control)
        }, input.ModifiedEvents);
        Assert.Equal("+^%~", new string(input.Characters.Skip(3).ToArray()));
        AssertAutoTypeStepsCleared(input);

        var consecutive = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeUseKeePassModifiers = true, AutoTypeSequence = "%a^b%z"
        }, new(123), 0, input: consecutive);
        Assert.Equal(new[]
        {
            ("a", AutoTypeModifiers.Alt), ("b", AutoTypeModifiers.Control), ("z", AutoTypeModifiers.Alt)
        }, consecutive.ModifiedEvents);
    }

    [Fact]
    public async Task LegacySequencesKeepLiteralModifiersAndExpandedFieldsRemainLiteral()
    {
        var legacy = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry { AutoTypeSequence = "+a^b%z" }, new(123), 0, input: legacy);
        Assert.Equal("+a^b%z", new string(legacy.Characters.ToArray()));
        Assert.Empty(legacy.ModifiedEvents);
        var modern = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeUseKeePassModifiers = true, UserName = "a+^%", AutoTypeSequence = "+{USERNAME}"
        }, new(123), 0, input: modern);
        Assert.Equal("a+^%", new string(modern.Characters.ToArray()));
        Assert.Equal(("a", AutoTypeModifiers.Shift), Assert.Single(modern.ModifiedEvents));
    }

    [Fact]
    public void KeePassModifiersRejectIncompleteGroupsAndCommands()
    {
        foreach (string sequence in new[] { "^", "+(abc", "^)", "+{DELAY 10}", "+(" + new string('^', 1) + ")" })
            Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.ValidateSequence(new PwEntry
            {
                AutoTypeUseKeePassModifiers = true, AutoTypeSequence = sequence
            }));
    }

    [Fact]
    public void KeePassModifierModeSurvivesEntrySerializationAndExecutionProjection()
    {
        var entry = new PwEntry { AutoTypeUseKeePassModifiers = true, AutoTypeSequence = "^a" };
        Assert.True(EntrySerialization.Deserialize(EntrySerialization.Serialize(entry)).AutoTypeUseKeePassModifiers);
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<PwEntry>(
            System.Text.Json.JsonSerializer.Serialize(entry, EntrySerialization.AutoTypeExecutionOptions),
            EntrySerialization.AutoTypeExecutionOptions)!.AutoTypeUseKeePassModifiers);
        Assert.False(System.Text.Json.JsonSerializer.Deserialize<PwEntry>("{\"AutoTypeSequence\":\"+a\"}")!.AutoTypeUseKeePassModifiers);
        Assert.Equal("{+}a{^}b{%}z{TAB}", AutoTypeService.EscapeLegacyKeysForKeePass("+a^b%z{TAB}", false, true));
    }

    [Fact]
    public async Task KeePassDefaultDelayTokensApplyToSubsequentTextAndSpecialKeys()
    {
        var entry = new PwEntry
        {
            AutoTypeSequence = "first{dElAy=250}second{TAB 2}{DELAY=0}last"
        };
        AutoTypeService.ValidateSequence(entry);
        IReadOnlyList<AutoTypeStep> steps = AutoTypeService.Parse(entry);
        try
        {
            Assert.Equal(new[] { "first", "second", string.Empty, "last" }, steps.Select(step => step.Text));
            Assert.Equal(new[] { 10, 250, 250, 0 }, steps.Select(step => step.KeypressDelayMilliseconds));
            Assert.Equal(new ushort[] { 9 }, steps.Where(step => step.Key != 0).Select(step => step.Key));
            Assert.Equal(2, Assert.Single(steps, step => step.Key != 0).RepeatCount);
        }
        finally { foreach (AutoTypeStep step in steps) step.ClearSensitiveText(); }

        IReadOnlyList<AutoTypeStep> environmentSteps = AutoTypeService.Parse(new PwEntry
        {
            AutoTypeSequence = "{DELAY=20}%PATH%"
        });
        try { Assert.Equal(20, Assert.Single(environmentSteps).KeypressDelayMilliseconds); }
        finally { foreach (AutoTypeStep step in environmentSteps) step.ClearSensitiveText(); }

        var input = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input);
        Assert.Equal("firstsecondlast", new string(input.Characters.ToArray()));
        Assert.Equal(new ushort[] { 9, 9 }, input.Keys);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public void KeePassDefaultDelayTokensRejectMalformedAndExcessiveSequences()
    {
        foreach (string invalid in new[] { "{DELAY=}", "{DELAY=-1}x", "{DELAY=10001}x" })
            Assert.Throws<InvalidDataException>(() =>
                AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = invalid }));

        Assert.Throws<InvalidDataException>(() =>
            AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = "{DELAY=1000}" + new string('x', 31) }));
        Assert.Throws<InvalidDataException>(() =>
            AutoTypeService.ValidateSequence(new PwEntry
            {
                AutoTypeSequence = "{DELAY 20000}{DELAY=500}" + new string('x', 21)
            }));
    }

    [Fact]
    public void KeePassSpecialKeyTokensCompileCaseInsensitivelyWithAliasesAndKeypadKeys()
    {
        string[] tokens =
        [
            "{TAB}", "{ENTER}", "{UP}", "{DOWN}", "{LEFT}", "{RIGHT}", "{INSERT}", "{INS}",
            "{DELETE}", "{DEL}", "{HOME}", "{END}", "{PGUP}", "{PGDN}", "{SPACE}",
            "{BACKSPACE}", "{BS}", "{BKSP}", "{BREAK}", "{CAPSLOCK}", "{ESC}", "{WIN}",
            "{LWIN}", "{RWIN}", "{APPS}", "{HELP}", "{NUMLOCK}", "{PRTSC}", "{SCROLLLOCK}",
            "{F1}", "{F16}", "{NUMPAD0}", "{NUMPAD9}", "{ADD}", "{SUBTRACT}", "{MULTIPLY}", "{DIVIDE}"
        ];
        ushort[] expected =
        [
            0x09, 0x0d, 0x26, 0x28, 0x25, 0x27, 0x2d, 0x2d,
            0x2e, 0x2e, 0x24, 0x23, 0x21, 0x22, 0x20, 0x08,
            0x08, 0x08, 0x03, 0x14, 0x1b, 0x5b, 0x5b, 0x5c,
            0x5d, 0x2f, 0x90, 0x2c, 0x91, 0x70, 0x7f, 0x60,
            0x69, 0x6b, 0x6d, 0x6a, 0x6f
        ];
        var entry = new PwEntry { AutoTypeSequence = string.Concat(tokens) };

        AutoTypeService.ValidateSequence(entry);
        IReadOnlyList<AutoTypeStep> steps = AutoTypeService.Parse(entry);
        try { Assert.Equal(expected, steps.Select(step => step.Key)); }
        finally { foreach (AutoTypeStep step in steps) step.ClearSensitiveText(); }
    }

    [Fact]
    public void KeePassAutoTypeKeyRepeatsAreBoundedAndEscapedSpecialCharactersStayLiteral()
    {
        var escaped = new PwEntry { AutoTypeSequence = "{+}{%}{^}{~}{(}{)}{[}{]}{{}{}}" };
        AutoTypeService.ValidateSequence(escaped);
        IReadOnlyList<AutoTypeStep> escapedSteps = AutoTypeService.Parse(escaped);
        try { Assert.Equal("+%^~()[]{}", string.Concat(escapedSteps.Select(step => step.Text))); }
        finally { foreach (AutoTypeStep step in escapedSteps) step.ClearSensitiveText(); }

        var repeated = new PwEntry { AutoTypeSequence = "a{tAb 3}{F1 2}{nUmPaD4}b" };
        AutoTypeService.ValidateSequence(repeated);
        IReadOnlyList<AutoTypeStep> repeatedSteps = AutoTypeService.Parse(repeated);
        try
        {
            Assert.Equal(new[] { 3, 2, 1 }, repeatedSteps.Where(step => step.Key != 0).Select(step => step.RepeatCount));
            Assert.Equal(new ushort[] { 9, 0x70, 0x64 }, repeatedSteps.Where(step => step.Key != 0).Select(step => step.Key));
        }
        finally { foreach (AutoTypeStep step in repeatedSteps) step.ClearSensitiveText(); }

        foreach (string invalid in new[] { "{TAB 0}", "{TAB -1}", "{TAB 1001}", "{F17}", "{NUMPAD10}" })
            Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = invalid }));
        string excessive = string.Concat(Enumerable.Repeat("{TAB 1000}", 5));
        Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = excessive }));
    }

    [Fact]
    public async Task AutoTypeExecutesRepeatedSpecialKeysInOrder()
    {
        var input = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry { AutoTypeSequence = "A{TAB 3}{F1 2}B" }, new(123), 0, input: input);
        Assert.Equal("AB", new string(input.Characters.ToArray()));
        Assert.Equal(new ushort[] { 9, 9, 9, 0x70, 0x70 }, input.Keys);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task KeePassClearFieldSelectsAllAndPressesBackspace()
    {
        var input = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry { AutoTypeSequence = "prefix{cLeArFiElD}suffix" },
            new(123), 0, input: input);

        Assert.Equal("prefixsuffix", new string(input.Characters.ToArray()));
        Assert.Equal(new ushort[] { 0x41, 0x08 }, input.Keys);
        Assert.Equal(("65", AutoTypeModifiers.Control), Assert.Single(input.ModifiedEvents));
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task PickCharsUsesStandardAndCustomFieldsAndReusesAnId()
    {
        var input = new FakeInput();
        var entry = new PwEntry
        {
            Password = "secret",
            AutoTypeSequence = "{PICKCHARS:Password:C=2,ID=one}{PICKCHARS:Password:C=2,ID=one}{TAB}{PICKCHARS:Token:C=1}"
        };
        entry.CustomFields.Add(new PwCustomField { Key = "Token", Value = "abc" });
        int calls = 0;
        var requests = new List<(string Field, string Source, int? Count, bool Hide)>();

        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input,
            pickChars: (request, _) =>
            {
                requests.Add((request.FieldName, new string(request.Source), request.Count, request.Hide));
                calls++;
                return Task.FromResult<AutoTypePickCharsResult?>(AutoTypePickCharsResult.FromText(calls == 1 ? "ec" : "b"));
            });

        Assert.Equal("ececb", new string(input.Characters.ToArray()));
        Assert.Equal(2, calls);
        Assert.Equal(("Password", "secret", 2, true), requests[0]);
        Assert.Equal(("Token", "abc", 1, true), requests[1]);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task PickCharsConvDMapsCharactersToDownKeysAndHonorsOffsetAndFormat()
    {
        var input = new FakeInput();
        var entry = new PwEntry
        {
            Password = "2c",
            AutoTypeSequence = "{PICKCHARS:Password:C=2,Conv=D,Conv-Offset=1}"
        };

        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input,
            pickChars: (request, _) => Task.FromResult<AutoTypePickCharsResult?>(AutoTypePickCharsResult.FromText("2c")));

        Assert.Equal(16, input.Keys.Count);
        Assert.All(input.Keys, key => Assert.Equal((ushort)0x28, key));
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public void PickCharsValidatesOptionsWithoutReadingTheSecret()
    {
        AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = "{PICKCHARS:Token:ID=x,C=1,Hide=False,Conv=D,Conv-Fmt=A0}" });
        foreach (string invalid in new[]
        {
            "{PICKCHARS:Password:C=0}", "{PICKCHARS:Password:Hide=maybe}",
            "{PICKCHARS:Password:Conv=X}", "{PICKCHARS:Password:Conv-Offset=1}",
            "{PICKCHARS:Password:ID=bad-id}", "{PICKCHARS:Password:Unknown=1}"
        })
            Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = invalid }));
    }

    [Fact]
    public async Task PickCharsStopsWhenTheDestinationChangesWhileTheDialogIsOpen()
    {
        var input = new FakeInput();
        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { Password = "secret", AutoTypeSequence = "a{PICKCHARS:Password:C=1}b" }, new(123), 0,
            input: input,
            pickChars: (request, _) =>
            {
                input.ForegroundWindow = new(456);
                return Task.FromResult<AutoTypePickCharsResult?>(AutoTypePickCharsResult.FromText("s"));
            }));
        Assert.Equal(new[] { 'a' }, input.Characters);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task PickFieldInsertsTheSelectedStandardOrCustomFieldWithoutExposingValuesToThePicker()
    {
        var input = new FakeInput();
        var entry = new PwEntry
        {
            Password = "synthetic-password",
            AutoTypeSequence = "x{PICKFIELD}y{PICKFIELD}z"
        };
        entry.CustomFields.Add(new PwCustomField { Key = "Token", Value = "synthetic-token" });
        var requests = new List<AutoTypePickFieldRequest>();
        int calls = 0;

        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input,
            pickField: (request, _) =>
            {
                requests.Add(request);
                calls++;
                string id = calls == 1 ? "PASSWORD" : request.Options.Single(option => option.DisplayName == "Token").Id;
                return Task.FromResult<string?>(id);
            });

        Assert.Equal("xsynthetic-passwordysynthetic-tokenz", new string(input.Characters.ToArray()));
        Assert.Equal(2, requests.Count);
        Assert.Contains(requests[0].Options, option => option.Id == "PASSWORD");
        Assert.DoesNotContain(requests[0].Options, option => option.DisplayName.Contains("synthetic", StringComparison.OrdinalIgnoreCase));
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task PickFieldRejectsUnknownSelectionsAndStopsOnTargetLoss()
    {
        var input = new FakeInput();
        await Assert.ThrowsAsync<ArgumentException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { Password = "synthetic", AutoTypeSequence = "{PICKFIELD}" }, new(123), 0, input: input,
            pickField: (_, _) => Task.FromResult<string?>("UNKNOWN")));

        var losingInput = new FakeInput();
        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { Password = "synthetic", AutoTypeSequence = "a{PICKFIELD}b" }, new(123), 0, input: losingInput,
            pickField: (_, _) =>
            {
                losingInput.ForegroundWindow = new(456);
                return Task.FromResult<string?>("PASSWORD");
            }));
        Assert.Equal(new[] { 'a' }, losingInput.Characters);
        AssertAutoTypeStepsCleared(losingInput);
    }

    [Fact]
    public void PickFieldValidatesItsSequenceOnlySyntax()
    {
        AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = "{PICKFIELD}" });
        Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = "{PICKFIELD:Password}" }));
        Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.ValidateSequence(new PwEntry
        {
            AutoTypeUseKeePassModifiers = true,
            AutoTypeSequence = "^{PICKFIELD}"
        }));
    }

    [Fact]
    public async Task ClipboardPlaceholdersReadAndWriteTransientTextWithoutTypingTheSetValue()
    {
        var input = new FakeInput();
        var writes = new List<string>();
        int reads = 0;
        var entry = new PwEntry
        {
            Password = "synthetic-password",
            AutoTypeSequence = "{CLIPBOARD-SET:/synthetic-{PASSWORD}/}A{CLIPBOARD}B"
        };

        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input,
            readClipboard: _ =>
            {
                reads++;
                return Task.FromResult<string?>("clipboard-value");
            },
            writeClipboard: (text, _) =>
            {
                writes.Add(text);
                return Task.FromResult(true);
            });

        Assert.Equal(["synthetic-synthetic-password"], writes);
        Assert.Equal(1, reads);
        Assert.Equal("Aclipboard-valueB", new string(input.Characters.ToArray()));
        Assert.DoesNotContain("synthetic-synthetic-password", input.PreparedTexts);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task ClipboardPlaceholdersValidateSyntaxAndFailClosedWhenAdapterIsMissing()
    {
        AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = "{CLIPBOARD}" });
        AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = "{CLIPBOARD-SET:/text/}" });
        Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.ValidateSequence(
            new PwEntry { AutoTypeSequence = "{CLIPBOARD-SET:/text/with/slash/}" }));
        Exception? malformed = Record.Exception(() => AutoTypeService.ValidateSequence(
            new PwEntry { AutoTypeSequence = "{CLIPBOARD-SET:/text}" }));
        Assert.NotNull(malformed);
        Assert.IsType<AutoTypeSyntaxException>(malformed);
        Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.ValidateSequence(new PwEntry
        {
            AutoTypeUseKeePassModifiers = true,
            AutoTypeSequence = "^{CLIPBOARD}"
        }));

        var input = new FakeInput();
        await Assert.ThrowsAsync<AutoTypeClipboardException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { AutoTypeSequence = "prefix{CLIPBOARD}" }, new(123), 0, input: input));
        Assert.Equal("prefix", new string(input.Characters.ToArray()));
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task PasswordEncIsDeferredToTheWindowsAdapterAndNeverUsesPlaintextOutput()
    {
        var input = new FakeInput();
        string? adapterInput = null;
        var entry = new PwEntry { Password = "synthetic-password", AutoTypeSequence = "prefix{PASSWORD_ENC}suffix" };

        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input,
            encryptPassword: (password, _) =>
            {
                adapterInput = password;
                return Task.FromResult<string?>("synthetic-dpapi-base64");
            });

        Assert.Equal("synthetic-password", adapterInput);
        Assert.Equal("prefixsynthetic-dpapi-base64suffix", new string(input.Characters.ToArray()));
        Assert.DoesNotContain("synthetic-password", input.PreparedTexts);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task PasswordEncFailsClosedWithoutAnAdapterAndClearsDeferredSteps()
    {
        var input = new FakeInput();

        await Assert.ThrowsAsync<AutoTypePasswordEncryptionException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { Password = "synthetic-password", AutoTypeSequence = "prefix{PASSWORD_ENC}" }, new(123), 0, input: input));

        Assert.Equal("prefix", new string(input.Characters.ToArray()));
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task WindowsPasswordEncryptionReturnsAUserBoundBase64PayloadOnlyOnWindows()
    {
        string? encrypted = await SQLitePass.UI.Services.WindowsPasswordEncryption.EncryptAsync("synthetic-password", CancellationToken.None);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Null(encrypted);
            return;
        }

        Assert.NotNull(encrypted);
        Assert.NotEqual("synthetic-password", encrypted);
        Assert.NotEmpty(Convert.FromBase64String(encrypted));
    }

    [Fact]
    public void KeePassClearFieldRejectsMalformedCommandsAndModifierGroups()
    {
        Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(new PwEntry
        {
            AutoTypeSequence = "{CLEARFIELD 1}"
        }));
        foreach (string sequence in new[] { "^{CLEARFIELD}", "^({CLEARFIELD})" })
            Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.ValidateSequence(new PwEntry
            {
                AutoTypeUseKeePassModifiers = true,
                AutoTypeSequence = sequence
            }));
    }

    [Fact]
    public async Task KeePassVKeySendsDecimalCodesAndPreservesHeldKeyOrder()
    {
        var input = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeSequence = "a{VKEY 13}{VKEY 91 D}e{VKEY 91 U}"
        }, new(123), 0, input: input);

        Assert.Equal("ae", new string(input.Characters.ToArray()));
        Assert.Equal(new[]
        {
            (Key: (ushort)13, Flags: AutoTypeVirtualKeyFlags.None),
            (Key: (ushort)91, Flags: AutoTypeVirtualKeyFlags.KeyDown),
            (Key: (ushort)91, Flags: AutoTypeVirtualKeyFlags.KeyUp)
        }, input.VirtualKeys);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public void KeePassVKeyValidatesFlagsRangesAndBalancedHolds()
    {
        AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = "{VKEY 13 E}{VKEY 13 N}" });
        AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = "{VKEY 91 D}{VKEY 91 U}" });
        foreach (string invalid in new[]
        {
            "{VKEY}", "{VKEY 0}", "{VKEY 256}", "{VKEY 13 EN}", "{VKEY 13 DD}",
            "{VKEY 91 U}", "{VKEY 91 D}{VKEY 91 D}", "{VKEY 91 D}"
        })
            Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = invalid }));
        Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = "{VKEY 16}" }));
    }

    [Fact]
    public async Task KeePassVKeyReleasesHeldKeyWhenTargetChanges()
    {
        var input = new FakeInput { LoseFocusAfterVirtualKeyDown = true };

        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { AutoTypeSequence = "{VKEY 91 D}{VKEY 91 U}" }, new(123), 0, input: input));

        Assert.Equal(new[]
        {
            (Key: (ushort)91, Flags: AutoTypeVirtualKeyFlags.KeyDown),
            (Key: (ushort)91, Flags: AutoTypeVirtualKeyFlags.KeyUp)
        }, input.VirtualKeys);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task KeePassAppActivateChangesTheVerifiedTarget()
    {
        var input = new FakeInput();

        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeSequence = "a{APPACTIVATE Editor}b"
        }, new(123), 0, input: input);

        Assert.Equal("ab", new string(input.Characters.ToArray()));
        Assert.Equal(new[] { "Editor" }, input.ActivatedWindowTitles);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public void KeePassAppActivateValidatesTitleAndModifiers()
    {
        AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = "{APPACTIVATE Login Window}" });
        foreach (string invalid in new[] { "{APPACTIVATE}", "{APPACTIVATE }", "{APPACTIVATE\nWindow}" })
            Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = invalid }));
        Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.ValidateSequence(new PwEntry
        {
            AutoTypeUseKeePassModifiers = true,
            AutoTypeSequence = "^{APPACTIVATE Login}"
        }));
    }

    [Fact]
    public async Task KeePassBeepSendsValidatedFrequencyAndDuration()
    {
        var input = new FakeInput();

        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            AutoTypeSequence = "a{BEEP 440 250}b"
        }, new(123), 0, input: input);

        Assert.Equal("ab", new string(input.Characters.ToArray()));
        Assert.Equal(new[] { (Frequency: 440, Duration: 250) }, input.Beeps);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public void KeePassBeepRejectsMalformedOrUnboundedParameters()
    {
        foreach (string invalid in new[]
        {
            "{BEEP}", "{BEEP 440}", "{BEEP 36 100}", "{BEEP 32768 100}",
            "{BEEP 440 -1}", "{BEEP 440 30001}", "{BEEP 440 100 1}"
        })
            Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = invalid }));

        AutoTypeService.ValidateSequence(new PwEntry { AutoTypeSequence = "{BEEP 37 0}{BEEP 32767 30000}" });
    }

    [Fact]
    public async Task GroupNotesPlaceholderTypesNotesFromTheEntryParentGroup()
    {
        var entry = new PwEntry { AutoTypeSequence = "{GROUP_NOTES}" };
        AutoTypeService.ValidateSequence(entry);
        Assert.Equal("Shared access steps", Assert.Single(AutoTypeService.Parse(entry, "Shared access steps")).Text);

        var input = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input, groupNotes: "Shared access steps");
        Assert.Equal("Shared access steps", new string(input.Characters.ToArray()));
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task GroupPlaceholdersExpandCaseInsensitivelyWithKeePassPathSeparator()
    {
        var entry = new PwEntry { AutoTypeSequence = "{group}|{group_path}|{group_notes}" };
        AutoTypeService.ValidateSequence(entry);
        IReadOnlyList<AutoTypeStep> parsed = AutoTypeService.Parse(entry, "Bank instructions", "Bank", "Accounts.Bank");
        Assert.Equal("Bank|Accounts.Bank|Bank instructions", string.Concat(parsed.Select(step => step.Text)));

        var input = new FakeInput();
        using var context = new AutoTypeEntryContext(entry, "Bank", "Accounts.Bank", "Bank instructions");
        await AutoTypeService.ExecuteAutoTypeAsync(context, new(123), 0, input: input);
        Assert.Equal("Bank|Accounts.Bank|Bank instructions", new string(input.Characters.ToArray()));
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task KeePassSelectedGroupPlaceholdersUseTheAuthenticatedEntryGroupContext()
    {
        var entry = new PwEntry { AutoTypeSequence = "{GROUP_SEL}|{GROUP_SEL_PATH}|{GROUP_SEL_NOTES}" };
        AutoTypeService.ValidateSequence(entry);
        Assert.Equal("Bank|Accounts.Bank|Bank instructions",
            string.Concat(AutoTypeService.Parse(entry, "Bank instructions", "Bank", "Accounts.Bank").Select(step => step.Text)));

        var input = new FakeInput();
        using var context = new AutoTypeEntryContext(entry, "Bank", "Accounts.Bank", "Bank instructions");
        await AutoTypeService.ExecuteAutoTypeAsync(context, new(123), 0, input: input);
        Assert.Equal("Bank|Accounts.Bank|Bank instructions", new string(input.Characters.ToArray()));
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task UrlComponentPlaceholdersMatchKeePassExamples()
    {
        const string url = "https://user:pw@keepass.info:80/path/example.php?q=e&s=t";
        var entry = new PwEntry
        {
            Url = url,
            AutoTypeSequence = "{url:rmvscm}|{URL:SCM}|{URL:HOST}|{URL:PORT}|{URL:PATH}|{URL:QUERY}|{URL:USERINFO}|{URL:USERNAME}|{URL:PASSWORD}"
        };
        AutoTypeService.ValidateSequence(entry);
        var input = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input);
        Assert.Equal("user:pw@keepass.info:80/path/example.php?q=e&s=t|https|keepass.info|80|/path/example.php|?q=e&s=t|user:pw|user|pw",
            new string(input.Characters.ToArray()));
        AssertAutoTypeStepsCleared(input);

        var relativeInput = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry
        {
            Url = "relative/path?query=value",
            AutoTypeSequence = "{URL:HOST}{URL:PORT}{URL:PATH}{URL:QUERY}{URL:USERINFO}"
        }, new(123), 0, input: relativeInput);
        Assert.Empty(relativeInput.Characters);
        AssertAutoTypeStepsCleared(relativeInput);
    }

    [Fact]
    public async Task UuidPlaceholderUsesKeePassHexEncodingOfTheEntryUuidBytes()
    {
        var entryId = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");
        var input = new FakeInput();
        await AutoTypeService.ExecuteAutoTypeAsync(new PwEntry { Id = entryId, AutoTypeSequence = "{uUiD}" },
            new(123), 0, input: input);
        Assert.Equal("33221100554477668899AABBCCDDEEFF", new string(input.Characters.ToArray()));
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public void DateTimePlaceholdersUseInvariantLocalAndUtcValuesFromOneSnapshot()
    {
        var entry = new PwEntry
        {
            AutoTypeSequence = "{DT_SIMPLE}|{DT_YEAR}|{DT_MONTH}|{DT_DAY}|{DT_HOUR}|{DT_MINUTE}|{DT_SECOND}|" +
                "{DT_UTC_SIMPLE}|{DT_UTC_YEAR}|{DT_UTC_MONTH}|{DT_UTC_DAY}|{DT_UTC_HOUR}|{DT_UTC_MINUTE}|{DT_UTC_SECOND}"
        };
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        IReadOnlyList<AutoTypeStep> steps = Array.Empty<AutoTypeStep>();
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            DateTimeOffset before = DateTimeOffset.Now;
            steps = AutoTypeService.Parse(entry);
            DateTimeOffset after = DateTimeOffset.Now;
            string[] values = string.Concat(steps.Select(step => step.Text)).Split('|');
            Assert.Equal(14, values.Length);
            Assert.Equal(14, values[0].Length);
            Assert.Equal(14, values[7].Length);
            Assert.Equal(values[0][..4], values[1]);
            Assert.Equal(values[0].Substring(4, 2), values[2]);
            Assert.Equal(values[0].Substring(6, 2), values[3]);
            Assert.Equal(values[0].Substring(8, 2), values[4]);
            Assert.Equal(values[0].Substring(10, 2), values[5]);
            Assert.Equal(values[0].Substring(12, 2), values[6]);
            Assert.Equal(values[7][..4], values[8]);
            Assert.Equal(values[7].Substring(4, 2), values[9]);
            Assert.Equal(values[7].Substring(6, 2), values[10]);
            Assert.Equal(values[7].Substring(8, 2), values[11]);
            Assert.Equal(values[7].Substring(10, 2), values[12]);
            Assert.Equal(values[7].Substring(12, 2), values[13]);

            DateTime localSnapshot = DateTime.ParseExact(values[0], "yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            DateTime utcSnapshot = DateTime.ParseExact(values[7], "yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            Assert.InRange(localSnapshot, before.LocalDateTime.AddSeconds(-1), after.LocalDateTime.AddSeconds(1));
            Assert.InRange(utcSnapshot, before.UtcDateTime.AddSeconds(-1), after.UtcDateTime.AddSeconds(1));
        }
        finally
        {
            foreach (AutoTypeStep step in steps) step.ClearSensitiveText();
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Fact]
    public async Task GroupNotesPlaceholderKeepsTheExistingExpandedTextLimit()
    {
        var input = new FakeInput();
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { AutoTypeSequence = "{GROUP_NOTES}" }, new(123), 0, input: input,
            groupNotes: new string('x', 4097)));
        Assert.Contains("limiti", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(input.Characters);
    }

    [Fact]
    public async Task AutoTypeGeneratesTimeOtpImmediatelyBeforeTypingIt()
    {
        var input = new FakeInput();
        var entry = new PwEntry { AutoTypeSequence = "{DELAY 50}{TIMEOTP}" };
        entry.CustomFields.Add(new PwCustomField
        {
            Key = "TimeOtp-Secret-Base32", Value = "GEZDGNBVGY3TQOJQ", IsProtected = true
        });

        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input);

        string generated = new(input.Characters.ToArray());
        Assert.Matches("^\\d{6}$", generated);
        Assert.Contains("0123456789", input.PreparedTexts);
        Assert.Contains(input.PreparedSnapshot, step => step.GenerateTimeOtpOnExecution);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task AutoTypeGeneratesHmacOtpThroughTheAtomicCounterCallback()
    {
        var input = new FakeInput();
        var entry = new PwEntry { AutoTypeSequence = "{HMACOTP}{TAB}" };
        entry.CustomFields.Add(new PwCustomField
        {
            Key = "HmacOtp-Secret-Base32", Value = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", IsProtected = true
        });
        int generated = 0;

        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input,
            generateHmacOtp: _ => { generated++; return Task.FromResult("755224"); });

        Assert.Equal(1, generated);
        Assert.Equal("755224", new string(input.Characters.ToArray()));
        Assert.Equal(new ushort[] { 9 }, input.Keys);
        Assert.Contains("0123456789", input.PreparedTexts);
        Assert.Contains(input.PreparedSnapshot, step => step.GenerateHmacOtpOnExecution);
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public void AutoTypeValidationDoesNotEchoAnUnsupportedSequenceIntoErrors()
    {
        var entry = new PwEntry { AutoTypeEnabled = true, AutoTypeSequence = "synthetic-prefix{unsupported-secret}" };
        var error = Assert.Throws<InvalidDataException>(() => AutoTypeService.ValidateSequence(entry));
        Assert.DoesNotContain("unsupported-secret", error.Message, StringComparison.Ordinal);
    }
    [Fact]
    public async Task ChangedTitleIsRejectedBeforeTyping()
    {
        var input = new FakeInput();
        await Assert.ThrowsAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(new PwEntry { Password = "synthetic" }, new(123), 0, input: input, expectedTitle: "Another tab"));
        Assert.Empty(input.Characters);
    }
    [Fact]
    public async Task CancelledSessionDoesNotActivateOrType()
    {
        var input = new FakeInput(); using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AutoTypeService.ExecuteAutoTypeAsync(new PwEntry(), new(123), 0, cancellation.Token, input));
        Assert.Empty(input.Characters);
    }

    [Fact]
    public async Task CmdPlaceholderRunsAllowlistedDirectProcessAndCapturesOutput()
    {
        string executable = Path.Combine(Path.GetTempPath(), "sqlitepass-synthetic-command.exe");
        var input = new FakeInput();
        var entry = new PwEntry
        {
            Title = "Synthetic CMD entry",
            AutoTypeSequence = $"before{{CMD:!{executable} --flag!M=C,O=1,W=1,WS=H!}}after"
        };
        string? observedExecutable = null;
        string? observedArguments = null;

        await AutoTypeService.ExecuteAutoTypeAsync(entry, new(123), 0, input: input,
            runCommand: (request, _) =>
            {
                observedExecutable = request.ExecutablePath;
                observedArguments = request.Arguments;
                Assert.Equal("Synthetic CMD entry", request.EntryTitle);
                Assert.True(request.WaitForExit);
                Assert.True(request.CaptureOutput);
                Assert.Equal(AutoTypeCommandWindowStyle.Hidden, request.WindowStyle);
                return Task.FromResult<string?>("synthetic-output\r\n");
            });

        Assert.Equal(executable, observedExecutable);
        Assert.Equal("--flag", observedArguments);
        Assert.Equal("beforesynthetic-outputafter", input.SimulatedText.ToString());
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public async Task CmdPlaceholderRejectsShellRelativeAndUnsupportedOptions()
    {
        string executable = Path.Combine(Path.GetTempPath(), "sqlitepass-synthetic-command.exe");
        Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.Parse(new PwEntry
        {
            AutoTypeSequence = "{CMD:!powershell.exe!M=S,O=0,W=1!}"
        }));
        Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.Parse(new PwEntry
        {
            AutoTypeSequence = "{CMD:!relative.exe!M=C,O=0,W=1!}"
        }));
        Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.Parse(new PwEntry
        {
            AutoTypeSequence = $"^{{CMD:!{executable}!M=C,O=0,W=1!}}",
            AutoTypeUseKeePassModifiers = true
        }));
        Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.Parse(new PwEntry
        {
            AutoTypeSequence = $"{{CMD:!{executable}!M=C,V=RunAs,O=0,W=1!}}"
        }));
        Assert.Throws<AutoTypeSyntaxException>(() => AutoTypeService.Parse(new PwEntry
        {
            AutoTypeSequence = $"{{CMD:!{executable}!M=C,O=0,W=0!}}"
        }));

        var input = new FakeInput();
        await Assert.ThrowsAsync<AutoTypeCommandException>(() => AutoTypeService.ExecuteAutoTypeAsync(
            new PwEntry { AutoTypeSequence = $"prefix{{CMD:!{executable}!M=C,O=0,W=1!}}" }, new(123), 0, input: input));
        Assert.Equal("prefix", input.SimulatedText.ToString());
        AssertAutoTypeStepsCleared(input);
    }

    [Fact]
    public void CmdAllowlistAcceptsOnlyBoundedAbsolutePaths()
    {
        string executable = Path.Combine(Path.GetTempPath(), "sqlitepass-synthetic-command.exe");
        IReadOnlyList<string> normalized = AutoTypeCommandPolicy.ParseAllowlistText($" {executable} \r\n{executable}\r\n");
        Assert.Single(normalized);
        Assert.True(AutoTypeCommandPolicy.IsAllowed(executable, normalized));
        Assert.False(AutoTypeCommandPolicy.IsAllowed(Path.Combine(Path.GetTempPath(), "other.exe"), normalized));
        Assert.Throws<ArgumentException>(() => AutoTypeCommandPolicy.ParseAllowlistText("relative.exe"));
    }

    private static void AssertAutoTypeStepsCleared(FakeInput input)
    {
        Assert.NotNull(input.PreparedSteps);
        Assert.Empty(input.PreparedSteps);
        Assert.All(input.PreparedSnapshot, step => Assert.Empty(step.Text));
    }
}
