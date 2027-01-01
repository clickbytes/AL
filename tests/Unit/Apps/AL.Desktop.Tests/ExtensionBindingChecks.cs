using AL.Desktop;
using AL.Session.Contracts;
using static Same;

internal static class ExtensionBindingChecks
{
    internal static async Task RunAsync()
    {
        var first = new SessionInfo(Guid.NewGuid(), "cmd", 100, 1, 1, true, false);
        var observer = first with { Epoch = 2, CanWrite = false };
        await using var extensionController = new SessionController();
        // The binding checks only Connection identity. These test handles are never used for IPC.
        var originalConnection = new Connection(null!);
        var replacementConnection = new Connection(null!);
        var extensionTarget = new SessionTarget(first.Id, first.Epoch, 1);
        var extensionBinding = new SessionExtensionBinding(extensionController, originalConnection, extensionTarget, first.Shell, first.ProcessId);
        Equal(true, extensionBinding.IsForeground(originalConnection, extensionTarget));
        Equal(false, extensionBinding.IsForeground(replacementConnection, extensionTarget));
        Equal(false, extensionBinding.IsForeground(originalConnection, extensionTarget with { Activation = 2 }));
        Equal(false, extensionBinding.IsForeground(originalConnection, extensionTarget with { Epoch = 2 }));
        Equal(false, extensionBinding.IsForeground(originalConnection, extensionTarget with { Id = Guid.NewGuid() }));
        Equal(false, extensionBinding.IsForeground(originalConnection, null));
        Equal(true, extensionBinding.CanStop(originalConnection, first with { Id = Guid.NewGuid() }));
        Equal(false, extensionBinding.CanStop(replacementConnection, first));
        Equal(false, extensionBinding.CanStop(originalConnection, observer));
        Equal(false, extensionBinding.CanStop(originalConnection, first with { Epoch = 3 }));
    }
}
