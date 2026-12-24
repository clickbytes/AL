// A copy of this program is the other end of the pipe in the peer checks.
if (args is ["--peer", var role, var pipe])
{
    await PeerProcess.ServeAsync(role, pipe);
    return;
}

await WireChecks.RunAsync();
await PeerImageChecks.RunAsync();
await PeerAdmissionChecks.RunAsync();
