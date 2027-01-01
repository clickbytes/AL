// A copy of this program is the other end of the pipe in the peer checks.
if (args is ["--peer", var role, var pipe])
{
    await PeerProcess.ServeAsync(role, pipe);
    return 0;
}

var checks = new CheckList();
checks.Add("the wire format", WireChecks.RunAsync);
checks.Add("the image of a peer is verified", PeerImageChecks.RunAsync);
checks.Add("which peers are admitted", PeerAdmissionChecks.RunAsync);
return await checks.RunAsync(args);
