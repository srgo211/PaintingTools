using PaintingTools.Models;

namespace PaintingTools.Abstractions;

/// <summary>Вырезает картину из файла и сохраняет результат в файл.</summary>
public interface IPaintingCropper
{
    /// <summary>Выполняет детекцию картины и сохраняет результат в outputPathFile.</summary>
    void CropFileToFile(string inputPathFile, string outputPathFile, CropOptions options);
}

/// <summary>Разрезает изображение на части и сохраняет их в папку.</summary>
public interface IImageSplitter
{
    /// <summary>Разрезает изображение и возвращает пути к сохранённым файлам.</summary>
    IReadOnlyList<string> SplitToFourAndSave(string inputImagePath, string outputFolder, int marginPx);

    /// <summary>Разрезает изображение и возвращает пути к сохранённым файлам.</summary>
    IReadOnlyList<string> SplitToFourAndSave(string inputImagePath, string outputFolder, SettingsMargin margin);
}