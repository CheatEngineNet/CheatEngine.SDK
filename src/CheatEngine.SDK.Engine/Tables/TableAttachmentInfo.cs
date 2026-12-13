namespace CheatEngine.SDK.Engine.Tables;

/// <summary>Copied metadata for a named file embedded in the current table.</summary>
/// <param name="Name">The name stored by Cheat Engine.</param>
/// <param name="DoNotSave">Whether CE will omit the file when saving the table.</param>
public readonly record struct TableAttachmentInfo(string Name, bool DoNotSave);
