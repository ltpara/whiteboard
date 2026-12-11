using System;
using System.Linq;

namespace Whiteboard.Core.Models
{
    // Editing uses conservative JSON size estimates. The package writer also checks actual bytes.
    public static class DocumentCapacity
    {
        public const int MaximumPages = 500;
        public const int MaximumAssets = 500;
        public const int MaximumElementsPerPage = 10000;
        public const int MaximumStrokesPerPage = 10000;
        public const int MaximumPointsPerStroke = 100000;
        public const int MaximumPointsPerPage = 500000;
        public const long MaximumAssetBytes = 100L * 1024 * 1024;
        public const long MaximumPageBytes = 8L * 1024 * 1024;
        public const long MaximumManifestBytes = 1024 * 1024;

        public static string GetError(BoardDocument document)
        {
            if (document.Pages.Count > MaximumPages) return "课件最多支持 500 页，请另建一份课件。";
            if (document.Assets.Count > MaximumAssets ||
                document.Assets.Sum(asset => (long)asset.Data.Length) > MaximumAssetBytes)
                return "图片资源已达到上限（500 个或 100 MB），请使用较小的图片或另建课件。";
            long manifestBytes = 512 + TextBytes(document.Id) + TextBytes(document.Title) +
                document.Assets.Sum(asset => 256 + TextBytes(asset.Id) + TextBytes(asset.FileName) + TextBytes(asset.ContentType));
            if (manifestBytes > MaximumManifestBytes) return "课件名称或资源信息过长，请缩短后重试。";
            foreach (BoardPage page in document.Pages)
            {
                string error = GetPageError(page);
                if (error != null) return "页面“" + page.Title + "”：" + error;
            }
            return null;
        }

        public static string GetPageError(BoardPage page, BoardStroke pendingStroke = null)
        {
            if (page.Elements.Count > MaximumElementsPerPage) return "对象已达到上限，请在新页面继续编辑。";
            int strokes = page.Strokes.Count + (pendingStroke == null ? 0 : 1);
            long points = page.Strokes.Sum(stroke => (long)stroke.Points.Count) + (pendingStroke?.Points.Count ?? 0);
            if (strokes > MaximumStrokesPerPage || points > MaximumPointsPerPage ||
                page.Strokes.Any(stroke => stroke.Points.Count > MaximumPointsPerStroke) ||
                (pendingStroke != null && pendingStroke.Points.Count > MaximumPointsPerStroke))
                return "笔迹已达到上限，请在新页面继续书写。";
            foreach (BoardElement element in page.Elements)
            {
                if (element.Type == BoardElementType.Table)
                {
                    string content = element.Content ?? string.Empty;
                    string[] rows = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                    if (content.Length > 100000 || rows.Length > 50 || rows.Any(row => row.Split('|').Length > 50))
                        return "表格最多支持 50 行、50 列及 100000 个字符。";
                }
            }
            return EstimatePageBytes(page) + (pendingStroke == null ? 0 : StrokeBytes(pendingStroke)) > MaximumPageBytes
                ? "内容已接近单页保存容量，请减少内容或在新页面继续编辑。" : null;
        }

        public static long EstimatePageBytes(BoardPage page)
        {
            long bytes = 512 + TextBytes(page.Id) + TextBytes(page.Title) +
                TextBytes(page.BackgroundColor) + TextBytes(page.BackgroundAssetId);
            foreach (BoardElement element in page.Elements)
            {
                bytes += 768 + TextBytes(element.Id) + TextBytes(element.Content) + TextBytes(element.AssetId) +
                    TextBytes(element.GroupId) + TextBytes(element.FillColor) + TextBytes(element.TextColor) +
                    TextBytes(element.FontFamily);
                if (element.TextEffects != null)
                    bytes += TextEffectsBytes(element.TextEffects);
                if (element.RichText != null)
                    bytes += element.RichText.Paragraphs.Sum(paragraph => 256L + paragraph.Runs.Sum(run =>
                        384L + TextBytes(run.Text) + TextBytes(run.FontFamily) + TextBytes(run.Color) +
                        (run.Effects == null ? 0 : TextEffectsBytes(run.Effects))));
            }
            foreach (BoardStroke stroke in page.Strokes)
                bytes += StrokeBytes(stroke);
            if (page.MatchActivity != null)
                bytes += page.MatchActivity.Pairs.Sum(pair => 128 + TextBytes(pair.Id) +
                    TextBytes(pair.Prompt) + TextBytes(pair.Answer));
            if (page.ChoiceActivity != null)
                bytes += page.ChoiceActivity.Questions.Sum(question => 192 + TextBytes(question.Id) +
                    TextBytes(question.Prompt) + TextBytes(question.CorrectOptionId) +
                    question.Options.Sum(option => 96 + TextBytes(option.Id) + TextBytes(option.Text)));
            return bytes;
        }

        private static long TextEffectsBytes(BoardTextEffects effects) =>
            1280L + TextBytes(effects.ShadowColor) + TextBytes(effects.OutlineColor) + TextBytes(effects.GradientColor) +
            TextBytes(effects.GradientMiddleColor) + TextBytes(effects.HaloColor) + TextBytes(effects.TextureColor) +
            TextBytes(effects.PerspectiveColor) + TextBytes(effects.FillColor);

        public static long StrokeBytes(BoardStroke stroke)
        {
            return 192 + TextBytes(stroke.Id) + TextBytes(stroke.Color) + stroke.Points.Count * 64L;
        }

        private static long TextBytes(string text) { return (text?.Length ?? 0) * 6L; }
    }
}
