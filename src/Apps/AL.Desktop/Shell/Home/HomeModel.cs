namespace AL.Desktop;

internal sealed record HomeRow(Guid Id, string Name, string Detail, string? LastUsed);

/// <param name="NoSessions">True once the saved sessions were read and there is none.</param>
internal sealed record HomeModel(IReadOnlyList<HomeRow> Continue, IReadOnlyList<HomeRow> Recent,
    bool NoSessions, string? HostLine, string? Failure);
