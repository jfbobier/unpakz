namespace Unpakz.Presentation;

/// <summary>Asks the user for a destination folder (a native folder dialog in the app, a fake in tests). Returns null if they cancel.</summary>
public interface IFolderPicker
{
    string? Pick(string title, string? startFolder);
}

/// <summary>What to do with files that already exist at the destination.</summary>
public enum ReplaceChoice
{
    /// <summary>Stop: nothing is written.</summary>
    Cancel,

    /// <summary>Keep the existing files and extract everything else.</summary>
    Skip,

    /// <summary>Overwrite the existing files.</summary>
    Replace,
}

/// <summary>Questions the app must put to the user mid-operation.</summary>
public interface IPrompt
{
    /// <summary>Some files already exist at the destination: replace them, skip them, or stop.</summary>
    ReplaceChoice AskReplace(string message);
}
