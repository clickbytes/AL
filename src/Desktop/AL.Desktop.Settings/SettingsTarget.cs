namespace AL.Desktop;

/// <param name="Filter">What the keyboard list is filtered by when it opens.</param>
internal readonly record struct SettingsTarget(string PageId, string? FieldId = null, string? Filter = null);
