using ClassroomAi.Core.Translation;
using ClassroomAi.Onnx;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ClassroomAi.ConsoleHost;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--tutor")
            return await TutorHost.RunAsync(args[1], loadDedicatedTranslator: true);
        if (args.Length == 3 && args[0] == "--tutor" && args[2] == "--no-translator")
            return await TutorHost.RunAsync(args[1], loadDedicatedTranslator: false);
        if (args.Length == 2 && args[0] == "--translator")
            return await TutorHost.RunTranslatorOnlyAsync(args[1]);

        if (args.Length < 1 || args.Contains("--help", StringComparer.OrdinalIgnoreCase))
        {
            PrintUsage();
            return args.Length == 0 ? 2 : 0;
        }

        string modelDirectory = Path.GetFullPath(args[0]);
        TranslationDirection direction = args.Length > 1 ? ParseDirection(args[1]) : TranslationDirection.Auto;
        string initialText = args.Length > 2 ? string.Join(" ", args.Skip(2)) : null;
        var service = new MarianTranslationService(new MarianTranslationOptions(modelDirectory));
        Guid sessionId = Guid.NewGuid();

        try
        {
            if (initialText != null)
                await TranslateAsync(service, sessionId, direction, initialText);

            while (true)
            {
                Console.Write("输入句子（留空退出）> ");
                string text = Console.ReadLine();
                if (string.IsNullOrWhiteSpace(text)) break;
                await TranslateAsync(service, sessionId, direction, text);
            }

            return 0;
        }
        catch (TranslationResourceException exception)
        {
            Console.Error.WriteLine("离线翻译资源错误：" + exception.Message);
            return 3;
        }
        catch (TranslationIncompleteException exception)
        {
            Console.Error.WriteLine("翻译未完成：" + exception.Message);
            return 4;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("翻译失败：" + exception.Message);
            return 1;
        }
        finally
        {
            await service.DisposeAsync();
        }
    }

    private static async Task TranslateAsync(
        ITranslationService service,
        Guid sessionId,
        TranslationDirection direction,
        string text)
    {
        Guid turnId = Guid.NewGuid();
        var request = new TranslationRequest(text, direction, sessionId, turnId, revision: 1);
        TranslationResult result = await service.TranslateAsync(request, CancellationToken.None);
        if (result.Status == TranslationStatus.DirectionRequired)
        {
            Console.WriteLine("方向不明确，请使用 --en-zh 或 --zh-en 明确指定方向。");
            return;
        }

        Console.WriteLine(result.TranslatedText);
        Console.WriteLine($"方向：{result.Direction}　来源：{result.Status}　耗时：{result.Elapsed.TotalMilliseconds:F0} ms");
    }

    private static TranslationDirection ParseDirection(string value)
    {
        return value.ToLowerInvariant() switch
        {
            "--auto" => TranslationDirection.Auto,
            "--zh-en" => TranslationDirection.ChineseToEnglish,
            "--en-zh" => TranslationDirection.EnglishToChinese,
            _ => throw new ArgumentException("方向必须是 --auto、--zh-en 或 --en-zh。")
        };
    }

    private static void PrintUsage()
    {
        Console.WriteLine("ClassroomAi.ConsoleHost <Models/Translation 路径> [--auto|--zh-en|--en-zh] [句子]");
        Console.WriteLine("控制台宿主只引用独立 ClassroomAi.Core 和 ClassroomAi.Onnx 模块。");
    }
}
