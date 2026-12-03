using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Whiteboard.Core.Infrastructure
{
    public sealed class RasterPdfPage
    {
        public int PixelWidth { get; set; }
        public int PixelHeight { get; set; }
        public double WidthPoints { get; set; }
        public double HeightPoints { get; set; }
        public byte[] JpegData { get; set; }
    }

    public static class RasterPdfWriter
    {
        private const int MaximumPageCount = 500;
        private const int MaximumImageSide = 20000;
        private const int MaximumJpegLength = 20 * 1024 * 1024;
        private const long MaximumPdfImageLength = 250L * 1024 * 1024;

        public static void Write(string path, int pageCount, Func<int, RasterPdfPage> pageProvider)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("必须指定 PDF 文件路径。", "path");
            if (pageCount < 1 || pageCount > MaximumPageCount)
                throw new ArgumentOutOfRangeException("pageCount", "PDF 页面数量必须在 1 到 500 之间。");
            if (pageProvider == null) throw new ArgumentNullException("pageProvider");

            string fullPath = Path.GetFullPath(path);
            string temporaryPath = fullPath + ".tmp";
            string directory = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                throw new DirectoryNotFoundException("PDF 输出目录不存在。");

            try
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                WriteTemporaryPdf(temporaryPath, pageCount, pageProvider);
                if (File.Exists(fullPath)) File.Replace(temporaryPath, fullPath, null);
                else File.Move(temporaryPath, fullPath);
            }
            catch
            {
                try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
                catch { }
                throw;
            }
        }

        private static void WriteTemporaryPdf(string path, int pageCount, Func<int, RasterPdfPage> pageProvider)
        {
            int objectCount = 2 + pageCount * 3;
            var offsets = new long[objectCount + 1];
            long totalImageLength = 0;
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                65536, FileOptions.SequentialScan))
            {
                stream.Write(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x34, 0x0A,
                    0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A }, 0, 15);

                WriteObject(stream, offsets, 1, () => WriteAscii(stream,
                    "<< /Type /Catalog /Pages 2 0 R >>\n"));

                WriteObject(stream, offsets, 2, () =>
                {
                    WriteAscii(stream, "<< /Type /Pages /Count " + pageCount.ToString(CultureInfo.InvariantCulture) + " /Kids [");
                    for (int index = 0; index < pageCount; index++)
                    {
                        int pageObjectNumber = 3 + index * 3;
                        WriteAscii(stream, pageObjectNumber.ToString(CultureInfo.InvariantCulture) + " 0 R ");
                    }
                    WriteAscii(stream, "] >>\n");
                });

                for (int index = 0; index < pageCount; index++)
                {
                    RasterPdfPage page = pageProvider(index);
                    ValidatePage(page);
                    totalImageLength += page.JpegData.Length;
                    if (totalImageLength > MaximumPdfImageLength)
                        throw new InvalidDataException("导出的 PDF 图片数据超过 250 MB 限制。");

                    int pageObjectNumber = 3 + index * 3;
                    int imageObjectNumber = pageObjectNumber + 1;
                    int contentObjectNumber = pageObjectNumber + 2;
                    WritePageObject(stream, offsets, pageObjectNumber, imageObjectNumber,
                        contentObjectNumber, page);
                    WriteImageObject(stream, offsets, imageObjectNumber, page);
                    WriteContentObject(stream, offsets, contentObjectNumber,
                        page.WidthPoints, page.HeightPoints);
                }

                long crossReferenceOffset = stream.Position;
                WriteAscii(stream, "xref\n0 " + (objectCount + 1).ToString(CultureInfo.InvariantCulture) +
                    "\n0000000000 65535 f \n");
                for (int objectNumber = 1; objectNumber <= objectCount; objectNumber++)
                    WriteAscii(stream, offsets[objectNumber].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
                WriteAscii(stream, "trailer\n<< /Size " + (objectCount + 1).ToString(CultureInfo.InvariantCulture) +
                    " /Root 1 0 R >>\nstartxref\n" + crossReferenceOffset.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
                stream.Flush(true);
            }
        }

        private static void ValidatePage(RasterPdfPage page)
        {
            if (page == null || page.PixelWidth < 1 || page.PixelHeight < 1 ||
                page.PixelWidth > MaximumImageSide || page.PixelHeight > MaximumImageSide ||
                page.JpegData == null || page.JpegData.Length < 4 || page.JpegData.Length > MaximumJpegLength ||
                page.JpegData[0] != 0xFF || page.JpegData[1] != 0xD8 ||
                page.JpegData[page.JpegData.Length - 2] != 0xFF || page.JpegData[page.JpegData.Length - 1] != 0xD9 ||
                !IsFinite(page.WidthPoints) || !IsFinite(page.HeightPoints) ||
                page.WidthPoints <= 0 || page.HeightPoints <= 0 ||
                page.WidthPoints > 14400 || page.HeightPoints > 14400)
                throw new InvalidDataException("PDF 页面图像或尺寸无效。");
        }

        private static void WritePageObject(Stream stream, long[] offsets, int objectNumber,
            int imageObjectNumber, int contentObjectNumber, RasterPdfPage page)
        {
            WriteObject(stream, offsets, objectNumber, () =>
            {
                WriteAscii(stream, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " +
                    FormatNumber(page.WidthPoints) + " " + FormatNumber(page.HeightPoints) +
                    "] /Resources << /XObject << /Im0 " + imageObjectNumber.ToString(CultureInfo.InvariantCulture) +
                    " 0 R >> >> /Contents " + contentObjectNumber.ToString(CultureInfo.InvariantCulture) + " 0 R >>\n");
            });
        }

        private static void WriteImageObject(Stream stream, long[] offsets, int objectNumber, RasterPdfPage page)
        {
            WriteObject(stream, offsets, objectNumber, () =>
            {
                WriteAscii(stream, "<< /Type /XObject /Subtype /Image /Width " +
                    page.PixelWidth.ToString(CultureInfo.InvariantCulture) + " /Height " +
                    page.PixelHeight.ToString(CultureInfo.InvariantCulture) +
                    " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " +
                    page.JpegData.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n");
                stream.Write(page.JpegData, 0, page.JpegData.Length);
                WriteAscii(stream, "\nendstream\n");
            });
        }

        private static void WriteContentObject(Stream stream, long[] offsets, int objectNumber,
            double widthPoints, double heightPoints)
        {
            string content = "q\n" + FormatNumber(widthPoints) + " 0 0 " + FormatNumber(heightPoints) +
                " 0 0 cm\n/Im0 Do\nQ\n";
            byte[] data = Encoding.ASCII.GetBytes(content);
            WriteObject(stream, offsets, objectNumber, () =>
            {
                WriteAscii(stream, "<< /Length " + data.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n");
                stream.Write(data, 0, data.Length);
                WriteAscii(stream, "endstream\n");
            });
        }

        private static void WriteObject(Stream stream, long[] offsets, int objectNumber, Action writeBody)
        {
            offsets[objectNumber] = stream.Position;
            WriteAscii(stream, objectNumber.ToString(CultureInfo.InvariantCulture) + " 0 obj\n");
            writeBody();
            WriteAscii(stream, "endobj\n");
        }

        private static void WriteAscii(Stream stream, string value)
        {
            byte[] data = Encoding.ASCII.GetBytes(value);
            stream.Write(data, 0, data.Length);
        }

        private static string FormatNumber(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
