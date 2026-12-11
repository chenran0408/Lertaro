using Lertaro.Core.Wire;

namespace Lertaro.Core.Tests.Wire;

[TestClass]
public sealed class PipeRequestBinarySerializerTests
{
    [TestMethod]
    public async Task ProcessManagerTerminationFailureCarriesPidAndError()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage
        {
            Id = IpcMessageId.ProcessTerminationFailed, ProcessId = 1234, StringVal1 = "Access denied"
        });
        stream.Position = 0;
        var message = await PipeRequestBinarySerializer.ReadMessageAsync(stream);
        Assert.AreEqual(IpcMessageId.ProcessTerminationFailed, message.Id);
        Assert.AreEqual(1234u, message.ProcessId);
        Assert.AreEqual("Access denied", message.StringVal1);
    }

    [TestMethod]
    [DataRow(0, "")]
    [DataRow(4, "")]
    [DataRow(505, "CSRSS")]
    [DataRow(506, "lsass")]
    [DataRow(507, "wininit")]
    [DataRow(508, "winlogon")]
    [DataRow(509, "smss")]
    [DataRow(510, "services")]
    [DataRow(511, "dwm")]
    public void ProcessManagerProtectsWindowsProcesses(int pid, string name) =>
        Assert.IsTrue(Lertaro.Core.Hook.Commands.HookCommandHandler.IsProtectedProcess(pid, name));

    [TestMethod]
    public void ProcessManagerAllowsOrdinaryProcessNames() =>
        Assert.IsFalse(Lertaro.Core.Hook.Commands.HookCommandHandler.IsProtectedProcess(512, "notepad"));

    [TestMethod]
    public async Task InlineInputHandshake_PreservesSessionTargetAndNextFrame()
    {
        using var stream = new MemoryStream();
        IpcMessage[] messages = [new() { Id = IpcMessageId.InlineInputStarted, IntVal = 17, Hwnd = 0x123456789 },
            new() { Id = IpcMessageId.CompleteInlineInput, IntVal = 17, Hwnd = 456 },
            new() { Id = IpcMessageId.CompleteInlineInput, IntVal = 17, Hwnd = 456, BoolVal = true },
            new() { Id = IpcMessageId.FavoriteDoubleTapHotkey, IntVal = 3 },
            new() { Id = IpcMessageId.SetFavoriteDoubleTapOwners, StringList = ["0", "4"] },
            new() { Id = IpcMessageId.KeyChar, CharVal = 'x' }];
        foreach (var message in messages) await PipeRequestBinarySerializer.WriteMessageAsync(stream, message);
        stream.Position = 0;
        foreach (var expected in messages)
        {
            var actual = await PipeRequestBinarySerializer.ReadMessageAsync(stream);
            Assert.AreEqual(expected.Id, actual.Id); Assert.AreEqual(expected.IntVal, actual.IntVal);
            Assert.AreEqual(expected.Hwnd, actual.Hwnd); Assert.AreEqual(expected.BoolVal, actual.BoolVal);
            Assert.AreEqual(expected.CharVal, actual.CharVal);
            CollectionAssert.AreEqual(expected.StringList?.ToArray() ?? [], actual.StringList?.ToArray() ?? []);
        }
    }
    [TestMethod]
    public async Task WakeRuleAndTestMessagesPreserveTheirPayloadAndFollowingFrame()
    {
        using var stream = new MemoryStream();
        IpcMessage[] messages = [new() { Id = IpcMessageId.QuickPanelWakeRule, Hwnd = 12345, StringVal1 = "rule", BoolVal = true },
            new() { Id = IpcMessageId.StartQuickPanelWakeTest, StringVal1 = "{\"Binding\":{}}" },
            new() { Id = IpcMessageId.QuickPanelWakeTestResult, StringVal1 = "test-id", StringVal2 = "Wake_TestSuccess" },
            new() { Id = IpcMessageId.StopQuickPanelWakeTest },
            new() { Id = IpcMessageId.SetHotkeyRecorderFocused, BoolVal = true },
            new() { Id = IpcMessageId.SetHotkeyRecorderFocused, BoolVal = false }, new() { Id = IpcMessageId.KeyChar, CharVal = 'x' }];
        foreach (var message in messages) await PipeRequestBinarySerializer.WriteMessageAsync(stream, message);
        stream.Position = 0;
        foreach (var expected in messages)
        {
            var actual = await PipeRequestBinarySerializer.ReadMessageAsync(stream);
            Assert.AreEqual(expected.Id, actual.Id); Assert.AreEqual(expected.Hwnd, actual.Hwnd);
            Assert.AreEqual(expected.BoolVal, actual.BoolVal); Assert.AreEqual(expected.StringVal1 ?? "", actual.StringVal1 ?? "");
            Assert.AreEqual(expected.StringVal2 ?? "", actual.StringVal2 ?? ""); Assert.AreEqual(expected.CharVal, actual.CharVal);
        }
    }
    [TestMethod]
    public async Task MouseWakeCarriesItsTargetWindowAndDoesNotDesynchronizeTheNextMessage()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage { Id = IpcMessageId.QuickPanelMouseGesture, Hwnd = 0x123456789 });
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage { Id = IpcMessageId.KeyChar, CharVal = 'x' });
        stream.Position = 0;
        var gesture = await PipeRequestBinarySerializer.ReadMessageAsync(stream);
        Assert.AreEqual(IpcMessageId.QuickPanelMouseGesture, gesture.Id); Assert.AreEqual(0x123456789L, gesture.Hwnd);
        Assert.AreEqual('x', (await PipeRequestBinarySerializer.ReadMessageAsync(stream)).CharVal);
    }

    [TestMethod]
    public async Task WriteStringAsync_ThenReadStringAsync_RoundTrips()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteStringAsync(stream, "ping");
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadStringAsync(stream);

        Assert.AreEqual("ping", result);
    }

    [TestMethod]
    public async Task WriteMessageAsync_SimpleMessage_RoundTripsId()
    {
        using var stream = new MemoryStream();
        var message = new IpcMessage { Id = IpcMessageId.Stop };
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, message);
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.Stop, result.Id);
    }

    [TestMethod]
    public async Task WriteMessageAsync_MessageWithHwndAndString_RoundTripsAllFields()
    {
        using var stream = new MemoryStream();
        var message = new IpcMessage
        {
            Id = IpcMessageId.NavigateDialog,
            Hwnd = 0x1234ABCD,
            StringVal1 = @"C:\Users\test"
        };
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, message);
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.NavigateDialog, result.Id);
        Assert.AreEqual(0x1234ABCD, result.Hwnd);
        Assert.AreEqual(@"C:\Users\test", result.StringVal1);
    }

    [TestMethod]
    public async Task WriteMessageAsync_MouseMessage_RoundTripsCoordinates()
    {
        using var stream = new MemoryStream();
        var message = new IpcMessage { Id = IpcMessageId.MouseClick, MouseX = 100, MouseY = -50 };
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, message);
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(100, result.MouseX);
        Assert.AreEqual(-50, result.MouseY);
    }

    [TestMethod]
    public async Task WriteMessageAsync_ExplorerActivated_RoundTripsAllFields()
    {
        using var stream = new MemoryStream();
        var message = new IpcMessage
        {
            Id = IpcMessageId.ExplorerActivated,
            Hwnd = 42,
            StringVal1 = "explorer.exe",
            StringVal2 = @"C:\Windows",
            IsDesktop = true
        };
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, message);
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(42, result.Hwnd);
        Assert.AreEqual("explorer.exe", result.StringVal1);
        Assert.AreEqual(@"C:\Windows", result.StringVal2);
        Assert.IsTrue(result.IsDesktop);
    }

    [TestMethod]
    public async Task WriteMessageAsync_PathCaptured_RoundTripsSourceFlags()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage
        {
            Id = IpcMessageId.PathCaptured,
            StringVal1 = @"D:\Downloads",
            IsDesktop = false,
            IsDialog = true
        });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(@"D:\Downloads", result.StringVal1);
        Assert.IsFalse(result.IsDesktop);
        Assert.IsTrue(result.IsDialog);
    }

    [TestMethod]
    public async Task WriteMessageAsync_MultipleMessages_RoundTripInOrderOnSameStream()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage { Id = IpcMessageId.KeyEnter });
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage { Id = IpcMessageId.KeyEscape });
        stream.Position = 0;

        var first = await PipeRequestBinarySerializer.ReadMessageAsync(stream);
        var second = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.KeyEnter, first.Id);
        Assert.AreEqual(IpcMessageId.KeyEscape, second.Id);
    }

    [TestMethod]
    public async Task ReadMessageAsync_CorruptedMagicHeader_ThrowsInvalidDataException()
    {
        using var stream = new MemoryStream(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0 });

        await Assert.ThrowsExactlyAsync<InvalidDataException>(
            () => PipeRequestBinarySerializer.ReadMessageAsync(stream));
    }

    [TestMethod]
    public async Task WriteMessageAsync_QuickPanelHotkey_RoundTripsId()
    {
        // An id the writer's switch does not name is written as a bare header and read back as one, so a
        // message added without its serializer arm still round-trips its Id and only loses its payload.
        // This one carries none, which is exactly why the omission would be invisible: it would look
        // like it worked. Pinned here so the arm cannot be dropped later, when the message may not be
        // empty any more.
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(
            stream, new IpcMessage { Id = IpcMessageId.QuickPanelHotkey });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.QuickPanelHotkey, result.Id);
    }

    [TestMethod]
    public async Task WriteMessageAsync_QuickNavigationHotkey_RoundTripsId()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(
            stream, new IpcMessage { Id = IpcMessageId.QuickNavigationHotkey });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.QuickNavigationHotkey, result.Id);
    }

    [TestMethod]
    public async Task WriteMessageAsync_RequestOpenedFolders_RoundTripsId()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(
            stream, new IpcMessage { Id = IpcMessageId.RequestOpenedFolders });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.RequestOpenedFolders, result.Id);
    }

    [TestMethod]
    public async Task WriteMessageAsync_OpenedFolders_RoundTripsPaths()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage
        {
            Id = IpcMessageId.OpenedFoldersCaptured,
            StringList = new[] { @"D:\Projects", @"C:\Work" }
        });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        CollectionAssert.AreEqual(new[] { @"D:\Projects", @"C:\Work" }, result.StringList!.ToArray());
    }

    // The Hook asks the App to run a tool (it cannot do so itself while elevated) and the App reports back
    // which output file it filled, so both directions have to survive the pipe intact.
    [TestMethod]
    public async Task WriteMessageAsync_RunTool_RoundTripsOutputAndTool()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage
        {
            Id = IpcMessageId.RunTool,
            StringVal1 = @"C:\Users\testuser\AppData\Local\Temp\lertaro-dopusrt-1a2b.xml",
            StringVal2 = @"C:\Program Files\GPSoftware\Directory Opus\dopusrt.exe"
        });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.RunTool, result.Id);
        Assert.AreEqual(@"C:\Users\testuser\AppData\Local\Temp\lertaro-dopusrt-1a2b.xml", result.StringVal1);
        Assert.AreEqual(@"C:\Program Files\GPSoftware\Directory Opus\dopusrt.exe", result.StringVal2);
    }

    [TestMethod]
    public async Task WriteMessageAsync_ToolResult_RoundTripsOutcome()
    {
        using var stream = new MemoryStream();
        await PipeRequestBinarySerializer.WriteMessageAsync(stream, new IpcMessage
        {
            Id = IpcMessageId.ToolResult,
            StringVal1 = @"C:\Users\testuser\AppData\Local\Temp\lertaro-dopusrt-1a2b.xml",
            BoolVal = true,
            IntVal = 4242
        });
        stream.Position = 0;

        var result = await PipeRequestBinarySerializer.ReadMessageAsync(stream);

        Assert.AreEqual(IpcMessageId.ToolResult, result.Id);
        Assert.AreEqual(@"C:\Users\testuser\AppData\Local\Temp\lertaro-dopusrt-1a2b.xml", result.StringVal1);
        Assert.IsTrue(result.BoolVal);
        Assert.AreEqual(4242, result.IntVal);
    }
}
