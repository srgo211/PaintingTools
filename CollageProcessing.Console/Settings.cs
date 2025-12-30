using PaintingTools.Models;

namespace CollageProcessing.Console;

public record Settings
{
    public required string InputFolder { get; init; }
    public required string OutputFolder { get; init; }
    public required string Key { get; init; }
    public SettingsMargin Margin { get; init; }

    public bool IsDeleteFile { get; init; } = true;



    public static string GetFullPathDirectory(string nameDirectory = "Datas")
    {
        string currentDirectory = Environment.CurrentDirectory;      
        string pathDirectory = Path.Combine(currentDirectory, nameDirectory);
        if (!Directory.Exists(nameDirectory)) Directory.CreateDirectory(pathDirectory);

        return pathDirectory;
    }
}
