using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace Whiteboard.App
{
    /// <summary>
    /// Zero-dependency in-process wrapper around Windows 10/11 built-in WinRT
    /// <c>Windows.Media.Ocr.OcrEngine</c>. Requires no extra model downloads or SDK paths.
    /// </summary>
    internal static class WindowsBuiltInOcrService
    {
        private static readonly Regex CjkSpaceRegex = new Regex(
            @"(?<=[\u4e00-\u9fff])\s+(?=[\u4e00-\u9fff])",
            RegexOptions.Compiled);

        private static readonly Regex StrayVerticalStrokeRegex = new Regex(
            @"(?:^|(?<=\s))丨(?=\s+[A-Za-z])",
            RegexOptions.Compiled);

        public static bool IsAvailable(out string languageDescription)
        {
            languageDescription = "未检测到 Windows 内置 OCR 语言包";
            try
            {
                Type ocrEngineType = Type.GetType("Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType=WindowsRuntime");
                if (ocrEngineType == null) return false;

                PropertyInfo langsProp = ocrEngineType.GetProperty("AvailableRecognizerLanguages", BindingFlags.Public | BindingFlags.Static);
                var langs = langsProp?.GetValue(null) as IEnumerable;
                var tags = new List<string>();
                if (langs != null)
                {
                    Type languageType = Type.GetType("Windows.Globalization.Language, Windows.Globalization, ContentType=WindowsRuntime");
                    PropertyInfo tagProp = languageType?.GetProperty("LanguageTag");
                    foreach (object lang in langs)
                    {
                        string tag = (tagProp ?? lang?.GetType().GetProperty("LanguageTag"))?.GetValue(lang) as string;
                        if (!string.IsNullOrWhiteSpace(tag))
                            tags.Add(tag);
                    }
                }
                if (tags.Count == 0) return false;
                languageDescription = string.Join(" / ", tags);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static async Task<string> RecognizeBitmapAsync(BitmapSource bitmap, CancellationToken cancellationToken)
        {
            if (bitmap == null) throw new ArgumentNullException(nameof(bitmap));
            cancellationToken.ThrowIfCancellationRequested();

            string tempPath = Path.Combine(Path.GetTempPath(), "wb-ocr-" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    encoder.Save(fs);
                }

                return await RecognizeFileAsync(tempPath, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); }
                    catch { }
                }
            }
        }

        public static Task<string> RecognizeFileAsync(string imageFilePath, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(imageFilePath) || !File.Exists(imageFilePath))
                throw new FileNotFoundException("找不到需要识别的图片文件。", imageFilePath);

            return Task.Run(() => RecognizeFileCore(Path.GetFullPath(imageFilePath), cancellationToken), cancellationToken);
        }

        private static string RecognizeFileCore(string fullPath, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Type storageFileType = Type.GetType("Windows.Storage.StorageFile, Windows.Storage, ContentType=WindowsRuntime")
                ?? throw new NotSupportedException("当前系统不支持 Windows.Storage WinRT 接口。");
            Type fileAccessModeType = Type.GetType("Windows.Storage.FileAccessMode, Windows.Storage, ContentType=WindowsRuntime")
                ?? throw new NotSupportedException("无法加载 FileAccessMode 类型。");
            Type bitmapDecoderType = Type.GetType("Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics.Imaging, ContentType=WindowsRuntime")
                ?? throw new NotSupportedException("无法加载 BitmapDecoder 类型。");
            Type ocrEngineType = Type.GetType("Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType=WindowsRuntime")
                ?? throw new NotSupportedException("当前系统不支持 Windows 内置 OCR 引擎。");

            object engine = CreateBestOcrEngine(ocrEngineType);
            if (engine == null)
                throw new InvalidOperationException("未找到可用的 Windows OCR 语言包（请在系统设置中保留中文或英文语言包）。");

            MethodInfo getFileMethod = storageFileType.GetMethod("GetFileFromPathAsync", new[] { typeof(string) });
            object getFileOp = getFileMethod.Invoke(null, new object[] { fullPath });
            object storageFile = AwaitWinRtOperation(getFileOp, getFileMethod.ReturnType, cancellationToken);

            object readMode = Enum.Parse(fileAccessModeType, "Read");
            MethodInfo openMethod = storageFileType.GetMethod("OpenAsync", new[] { fileAccessModeType });
            object openOp = openMethod.Invoke(storageFile, new[] { readMode });
            object stream = AwaitWinRtOperation(openOp, openMethod.ReturnType, cancellationToken);

            try
            {
                MethodInfo createDecoder = FindSingleArgMethod(bitmapDecoderType, "CreateAsync");
                object decoderOp = createDecoder.Invoke(null, new[] { stream });
                object decoder = AwaitWinRtOperation(decoderOp, createDecoder.ReturnType, cancellationToken);

                MethodInfo getSoftwareBitmap = bitmapDecoderType.GetMethod("GetSoftwareBitmapAsync", Type.EmptyTypes);
                object sbmpOp = getSoftwareBitmap.Invoke(decoder, null);
                object softwareBitmap = AwaitWinRtOperation(sbmpOp, getSoftwareBitmap.ReturnType, cancellationToken);

                try
                {
                    MethodInfo recognizeMethod = FindSingleArgMethod(ocrEngineType, "RecognizeAsync");
                    object ocrOp = recognizeMethod.Invoke(engine, new[] { softwareBitmap });
                    object ocrResult = AwaitWinRtOperation(ocrOp, recognizeMethod.ReturnType, cancellationToken);
                    Type ocrResultType = recognizeMethod.ReturnType.IsGenericType
                        ? recognizeMethod.ReturnType.GetGenericArguments()[0]
                        : ocrResult?.GetType();

                    return ExtractAndNormalizeLines(ocrResult, ocrResultType);
                }
                finally
                {
                    (softwareBitmap as IDisposable)?.Dispose();
                }
            }
            finally
            {
                (stream as IDisposable)?.Dispose();
            }
        }

        private static object CreateBestOcrEngine(Type ocrEngineType)
        {
            // Prefer an English recognizer if installed; otherwise fall back to user profile language (e.g. zh-Hans-CN which reads both CN + EN)
            try
            {
                PropertyInfo langsProp = ocrEngineType.GetProperty("AvailableRecognizerLanguages", BindingFlags.Public | BindingFlags.Static);
                if (langsProp?.GetValue(null) is IEnumerable langs)
                {
                    Type languageType = Type.GetType("Windows.Globalization.Language, Windows.Globalization, ContentType=WindowsRuntime");
                    PropertyInfo tagProp = languageType?.GetProperty("LanguageTag");
                    object preferredLang = null;
                    foreach (object lang in langs)
                    {
                        string tag = (tagProp ?? lang?.GetType().GetProperty("LanguageTag"))?.GetValue(lang) as string ?? string.Empty;
                        if (tag.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                        {
                            preferredLang = lang;
                            break;
                        }
                    }
                    if (preferredLang != null)
                    {
                        MethodInfo tryCreateFromLang = FindSingleArgMethod(ocrEngineType, "TryCreateFromLanguage");
                        object enEngine = tryCreateFromLang?.Invoke(null, new[] { preferredLang });
                        if (enEngine != null) return enEngine;
                    }
                }
            }
            catch
            {
            }

            MethodInfo fromProfile = ocrEngineType.GetMethod("TryCreateFromUserProfileLanguages", BindingFlags.Public | BindingFlags.Static);
            return fromProfile?.Invoke(null, null);
        }

        private static MethodInfo FindSingleArgMethod(Type type, string name)
        {
            foreach (MethodInfo m in type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance))
            {
                if (m.Name == name && m.GetParameters().Length == 1)
                    return m;
            }
            throw new MissingMethodException(type.FullName, name);
        }

        private static object AwaitWinRtOperation(object asyncOp, Type asyncOpInterfaceType, CancellationToken cancellationToken)
        {
            if (asyncOp == null) throw new InvalidOperationException("WinRT 异步操作返回为空。");

            Type asyncInfoType = Type.GetType("Windows.Foundation.IAsyncInfo, Windows.Foundation, ContentType=WindowsRuntime")
                ?? asyncOpInterfaceType
                ?? asyncOp.GetType();
            PropertyInfo statusProp = asyncInfoType.GetProperty("Status")
                ?? asyncOpInterfaceType?.GetProperty("Status")
                ?? asyncOp.GetType().GetProperty("Status");
            PropertyInfo errorCodeProp = asyncInfoType.GetProperty("ErrorCode")
                ?? asyncOpInterfaceType?.GetProperty("ErrorCode")
                ?? asyncOp.GetType().GetProperty("ErrorCode");
            MethodInfo cancelMethod = asyncInfoType.GetMethod("Cancel")
                ?? asyncOpInterfaceType?.GetMethod("Cancel")
                ?? asyncOp.GetType().GetMethod("Cancel");
            MethodInfo getResults = asyncOpInterfaceType?.GetMethod("GetResults")
                ?? asyncOp.GetType().GetMethod("GetResults");

            if (statusProp == null || getResults == null)
                throw new NotSupportedException("无法通过反射访问 Windows.Foundation.IAsyncOperation 接口。");

            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (true)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    try { cancelMethod?.Invoke(asyncOp, null); }
                    catch { }
                    cancellationToken.ThrowIfCancellationRequested();
                }

                string statusName = statusProp.GetValue(asyncOp)?.ToString() ?? string.Empty;
                if (string.Equals(statusName, "Completed", StringComparison.Ordinal))
                    return getResults.Invoke(asyncOp, null);
                if (string.Equals(statusName, "Error", StringComparison.Ordinal))
                {
                    Exception err = errorCodeProp?.GetValue(asyncOp) as Exception;
                    throw err ?? new InvalidOperationException("Windows OCR 识别失败。");
                }
                if (string.Equals(statusName, "Canceled", StringComparison.Ordinal))
                    throw new OperationCanceledException();
                if (DateTime.UtcNow > deadline)
                    throw new TimeoutException("Windows OCR 识别超时。");

                Thread.Sleep(15);
            }
        }

        private static string ExtractAndNormalizeLines(object ocrResult, Type ocrResultType)
        {
            if (ocrResult == null) return string.Empty;
            Type resolvedResultType = ocrResultType ?? ocrResult.GetType();
            Type ocrLineType = Type.GetType("Windows.Media.Ocr.OcrLine, Windows.Foundation, ContentType=WindowsRuntime");
            PropertyInfo lineTextProp = ocrLineType?.GetProperty("Text");

            var sb = new StringBuilder();
            PropertyInfo linesProp = resolvedResultType.GetProperty("Lines") ?? ocrResult.GetType().GetProperty("Lines");
            if (linesProp?.GetValue(ocrResult) is IEnumerable lines)
            {
                foreach (object line in lines)
                {
                    string lineText = (lineTextProp ?? line?.GetType().GetProperty("Text"))?.GetValue(line) as string;
                    if (!string.IsNullOrWhiteSpace(lineText))
                    {
                        if (sb.Length > 0) sb.AppendLine();
                        sb.Append(NormalizeOcrText(lineText));
                    }
                }
            }
            if (sb.Length > 0) return sb.ToString().Trim();

            PropertyInfo textProp = resolvedResultType.GetProperty("Text") ?? ocrResult.GetType().GetProperty("Text");
            string fallback = textProp?.GetValue(ocrResult) as string ?? string.Empty;
            return NormalizeOcrText(fallback);
        }

        internal static string NormalizeOcrText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string text = raw.Trim();
            text = StrayVerticalStrokeRegex.Replace(text, "I");
            text = CjkSpaceRegex.Replace(text, string.Empty);
            while (text.Contains("  "))
                text = text.Replace("  ", " ");
            return text.Trim();
        }
    }
}
