
using CollageProcessing.Console;
using PaintingTools;
using PaintingTools.Abstractions;
using PaintingTools.Facade;
using PaintingTools.OpenCv;
using System.Diagnostics;


string titleApp = "Обработчик колажей_v1.0";
Console.Title = titleApp;
Info($"[{DateTime.Now}] Старт программы {titleApp}\n", ConsoleColor.Green);

const int DemoImageProcessingLimit = 10;

Settings settings;
try
{
    settings = AppSettingsLoader.LoadPhotoshopBatchOptions();
}
catch (Exception e)
{
    Info(e.Message, ConsoleColor.Red);
    Console.ReadKey(intercept: true);
    return;
}


if (!LicenseHmac.TryValidateCode(settings.Key, out var licenseInfo))
{
    Info(
        "Лицензионный ключ недействителен или срок его действия истёк.",
        ConsoleColor.Red);

    Info(
        "Для получения доступа свяжитесь с разработчиком:\n" +
        "Telegram: @srgo211\n" +
        "Email: srgo211@yandex.ru\n" +
        "Kwork: https://kwork.ru/user/srgo211",
        ConsoleColor.DarkYellow);
    Console.ReadKey(intercept: true);
    return;
}



ShowLicenseInfo(licenseInfo);





if (!Directory.Exists(settings.InputFolder))
{
    Info($"Данной папки не существует: {settings.InputFolder}", ConsoleColor.Red);
    Console.ReadKey(intercept: true);
    return;
}


Info($"Поиск файлов для обработки: {settings.InputFolder}");
var files = Directory.GetFiles(
        settings.InputFolder, "*.jpg", SearchOption.TopDirectoryOnly)
    .Concat(Directory.GetFiles(
        settings.InputFolder, "*.png", SearchOption.TopDirectoryOnly))
    .ToArray();


int countFiles = files?.Length ?? 0;
if (countFiles == 0)
{
    Info($"Нет файлов в папке: {settings.InputFolder}", ConsoleColor.DarkYellow);
    Console.ReadKey(intercept: true);
    return;
}

Info($"Нашли {countFiles} шт. для обработки");

IImageSplitter spliter = new OpenCvImageSplitter();
IPaintingCropper cropper = new OpenCvPaintingCropper();

var processor = new PaintingProcessor(cropper, spliter);

CropOptions cropOptions = new(0);

int id = 0;
int err = 0;
var sw = Stopwatch.StartNew();
sw.Start();
foreach (var file in files)
{

    string nameFile = Path.GetFileNameWithoutExtension(file);
    string ext = Path.GetExtension(file);

    Info($"[№{++id}] Обработка: {nameFile}", ConsoleColor.Gray);

    string pathDirForTask = Path.Combine(settings.OutputFolder, nameFile);
    if (!Directory.Exists(pathDirForTask)) Directory.CreateDirectory(pathDirForTask);

    try
    {
        //разрезаем фото на 4 части
        var paths = processor.SplitToFourAndSave(file, pathDirForTask, settings.Margin);

        string pathFileForTask1 = Path.Combine(pathDirForTask, "1.png");
        processor.CropFileToFile(paths[0], pathFileForTask1, cropOptions);
        Info($"[{id}] Обработали: {nameFile}", ConsoleColor.Gray);
    }
    catch (Exception e)
    {
        err++;

        Info($"Ошибка обработки файла {nameFile}\n{e.Message}\n", ConsoleColor.Red);
       
    }  

    if(settings.IsDeleteFile)
        DeleteFile(file);

    if (licenseInfo.Type == TypeLicense.Demo && id >= DemoImageProcessingLimit)
    {
        Info(
            "Достигнут лимит демо-версии.\n" +
            $"Максимальное количество обработок изображений: {DemoImageProcessingLimit}.\n" +
            $"Срок действия демо-версии: до {licenseInfo.ExpiresOn:dd.MM.yyyy}.\n" +
            "Для снятия ограничений свяжитесь с разработчиком:\n" +
            "Telegram: @srgo211\n" +
            "Email: srgo211@yandex.ru\n" +
            "Kwork: https://kwork.ru/user/srgo211",
            ConsoleColor.Red);

        break;
    }

}
sw.Stop();

var elapsed = sw.Elapsed;
var formatted = $"{(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}:{elapsed.Milliseconds:000}";



Info($"Обработали файлов {id} шт за {formatted}");
Info($"Результаты: {settings.OutputFolder}");
Info($"{DateTime.Now} Работа программы завершена, для выхода нажмите любую клавишу...", ConsoleColor.Green);
Console.ReadKey(intercept: true);


void DeleteFile(string file)
{
    try
    {
        File.Delete(file);
    }
    catch (Exception e)
    {
        Info($"Не смогли удалить файл: {file}", ConsoleColor.DarkYellow);        
    }    
}


void Info(string msg, ConsoleColor color = ConsoleColor.White)
{
    Console.ForegroundColor = color;
    Console.WriteLine(msg);
    Console.ResetColor();
}

void ShowLicenseInfo(LicenseInfo licenseInfo)
{
    if (licenseInfo.Type == TypeLicense.Demo)
    {
        Info(
            $"Активирована ДЕМО-версия.\n" +
            $"Срок действия: до {licenseInfo.ExpiresOn:dd.MM.yyyy}\n" +
            $"Доступно обработок изображений: {DemoImageProcessingLimit} шт.",
            ConsoleColor.Yellow);
        return;
    }

    Info(
        $"Активирована лицензия: {licenseInfo.Type}\n" +
        $"Срок действия: до {licenseInfo.ExpiresOn:dd.MM.yyyy}",
        ConsoleColor.Green);
}