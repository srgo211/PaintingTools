using PaintingTools.Abstractions;
using PaintingTools.Models;

namespace PaintingTools.Facade;

/// <summary>Фасад для операций разрезания и обрезки изображений.</summary>
public sealed class PaintingProcessor
{
    private readonly IPaintingCropper _cropper;
    private readonly IImageSplitter _splitter;

    /// <summary>Создаёт фасад обработки изображений.</summary>
    public PaintingProcessor(IPaintingCropper cropper, IImageSplitter splitter)
    {
        _cropper = cropper ?? throw new ArgumentNullException(nameof(cropper));
        _splitter = splitter ?? throw new ArgumentNullException(nameof(splitter));
    }

    /// <summary>Разрезает изображение и сохраняет части в папку.</summary>
    public IReadOnlyList<string> SplitToFourAndSave(string inputImagePath, string outputFolder, int marginPx) =>
        _splitter.SplitToFourAndSave(inputImagePath, outputFolder, marginPx);


    /// <summary>Разрезает изображение и сохраняет части в папку.</summary>
    public IReadOnlyList<string> SplitToFourAndSave(string inputImagePath, string outputFolder, SettingsMargin margin) =>
        _splitter.SplitToFourAndSave(inputImagePath, outputFolder, margin);


    /// <summary>Обрезает картину и сохраняет результат в файл.</summary>
    public void CropFileToFile(string inputPath, string outputPath, CropOptions options) =>
        _cropper.CropFileToFile(inputPath, outputPath, options);
}

