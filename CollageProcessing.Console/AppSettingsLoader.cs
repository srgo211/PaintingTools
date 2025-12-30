using PaintingTools.Models;
using System.Globalization;
using System.Text;

namespace CollageProcessing.Console;



public static class AppSettingsLoader
{
    public static Settings LoadPhotoshopBatchOptions()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "AppSettings.yaml");

        if (!File.Exists(path))
            throw new FileNotFoundException($"Файл настроек не найден: {path}");

        var lines = File.ReadAllLines(path, Encoding.UTF8);

        string? inputFolder = null;
        string? outputFolder = null;
        string? keyApp = null;
        bool? isDeleteFile = null;

        MarginBox? topLeft = null;
        MarginBox? topRight = null;
        MarginBox? bottomLeft = null;
        MarginBox? bottomRight = null;

        for (var lineNumber = 0; lineNumber < lines.Length; lineNumber++)
        {
            var rawLine = lines[lineNumber];
            var line = RemoveComment(rawLine).Trim();

            if (string.IsNullOrWhiteSpace(line))
                continue;

            var colonIndex = line.IndexOf(':');
            if (colonIndex <= 0)
                continue;

            var key = line[..colonIndex].Trim();
            var valueText = line[(colonIndex + 1)..].Trim();

            try
            {
                switch (key)
                {
                    case "InputFolder":
                        inputFolder = ParseString(valueText);
                        break;

                    case "OutputFolder":
                        outputFolder = ParseString(valueText);
                        break;

                    case "Margin_TopLeft":
                        topLeft = ParseMargin(valueText, key);
                        break;

                    case "Margin_TopRight":
                        topRight = ParseMargin(valueText, key);
                        break;

                    case "Margin_BottomLeft":
                        bottomLeft = ParseMargin(valueText, key);
                        break;

                    case "Margin_BottomRight":
                        bottomRight = ParseMargin(valueText, key);
                        break;

                    case "IsDeleteFile":
                        isDeleteFile = ParseBool(valueText, key);
                        break;

                    case "Key":
                        keyApp = ParseString(valueText);
                        break;
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    $"Ошибка в файле настроек {path} (строка {lineNumber + 1}): {ex.Message}");
            }
        }

        var settings = new Settings
        {
            InputFolder = inputFolder ?? "",
            OutputFolder = outputFolder ?? "",
            IsDeleteFile = isDeleteFile ?? true,
            Key = keyApp ?? "",

            Margin = new SettingsMargin
            {
                TopLeft = topLeft ?? new MarginBox(),
                TopRight = topRight ?? new MarginBox(),
                BottomLeft = bottomLeft ?? new MarginBox(),
                BottomRight = bottomRight ?? new MarginBox()
            }
        };

        Validate(settings);
        return settings;
    }

    // ---------------- HELPERS ----------------

    private static string RemoveComment(string line)
    {
        var index = line.IndexOf('#');
        return index >= 0 ? line[..index] : line;
    }

    private static string ParseString(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";

        value = value.Trim();

        if ((value.StartsWith('\'') && value.EndsWith('\'')) ||
            (value.StartsWith('"') && value.EndsWith('"')))
        {
            return value[1..^1];
        }

        return value;
    }

    private static bool ParseBool(string value, string name)
    {
        if (!bool.TryParse(value, out var result))
            throw new InvalidOperationException($"Некорректное значение {name}: '{value}'");

        return result;
    }

    private static MarginBox ParseMargin(string value, string name)
    {
        var parts = value.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != 4)
            throw new InvalidOperationException(
                $"Ожидается 4 значения (Left,Top,Right,Bottom) для {name}");

        return new MarginBox
        {
            Left = ParseInt(parts[0], $"{name}.Left"),
            Top = ParseInt(parts[1], $"{name}.Top"),
            Right = ParseInt(parts[2], $"{name}.Right"),
            Bottom = ParseInt(parts[3], $"{name}.Bottom")
        };
    }

    private static int ParseInt(string value, string name)
    {
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
            throw new InvalidOperationException($"Некорректное значение {name}: '{value}'");

        if (result < 0)
            throw new InvalidOperationException($"{name} не может быть отрицательным.");

        return result;
    }

    private static void Validate(Settings s)
    {
        if (string.IsNullOrWhiteSpace(s.InputFolder))
            throw new InvalidOperationException("InputFolder не задан.");

        if (string.IsNullOrWhiteSpace(s.OutputFolder))
            throw new InvalidOperationException("OutputFolder не задан.");
    }
}


