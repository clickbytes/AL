namespace AL.Commands;

// An action a feature adds to the fixed capabilities. It takes no value.
public sealed record CommandContribution(string Id, string Title, CapabilityScope Scope,
    string ExecutePermission, bool RequiresConfirmation = false);
