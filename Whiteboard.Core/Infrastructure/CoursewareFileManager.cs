using System;
using System.Collections.Generic;
using System.IO;

namespace Whiteboard.Core.Infrastructure
{
    public sealed class CoursewareFileManager
    {
        private static readonly HashSet<string> ReservedDeviceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        private readonly BoardDocumentStore _documentStore = new BoardDocumentStore();

        public string Rename(string documentPath, string newName)
        {
            string sourcePath = GetExistingCoursewarePath(documentPath);
            string name = NormalizeName(newName);
            string directory = Path.GetDirectoryName(sourcePath);
            string destinationPath = Path.Combine(directory, name + ".wboard");
            if (string.Equals(sourcePath, destinationPath, StringComparison.OrdinalIgnoreCase))
                return sourcePath;
            if (File.Exists(destinationPath))
                throw new IOException("已有同名课件，请换一个名称后重试。");

            string stagedPath = Path.Combine(directory, ".whiteboard-rename-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                _documentStore.CopyWithTitle(sourcePath, stagedPath, name);
                File.Move(sourcePath, destinationPath);
                try
                {
                    File.Replace(stagedPath, destinationPath, null);
                }
                catch
                {
                    try
                    {
                        File.Move(destinationPath, sourcePath);
                    }
                    catch (Exception rollbackException)
                    {
                        throw new IOException("重命名后的课件保留在新位置，但无法回滚内部标题更新：" + destinationPath,
                            rollbackException);
                    }
                    throw;
                }

                return destinationPath;
            }
            finally
            {
                if (File.Exists(stagedPath)) File.Delete(stagedPath);
            }
        }

        public string Duplicate(string documentPath)
        {
            string sourcePath = GetExistingCoursewarePath(documentPath);
            string directory = Path.GetDirectoryName(sourcePath);
            string sourceName = Path.GetFileNameWithoutExtension(sourcePath);
            string temporaryPath = Path.Combine(directory, ".whiteboard-copy-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                for (int copyNumber = 1; copyNumber <= 10000; copyNumber++)
                {
                    string suffix = copyNumber == 1 ? " - 副本" : " - 副本 (" + copyNumber + ")";
                    string destinationPath = Path.Combine(directory, sourceName + suffix + ".wboard");
                    if (File.Exists(destinationPath)) continue;

                    try
                    {
                        _documentStore.CopyWithTitle(sourcePath, temporaryPath, sourceName + suffix);
                        File.Move(temporaryPath, destinationPath);
                        return destinationPath;
                    }
                    catch (IOException)
                    {
                        if (!File.Exists(destinationPath)) throw;
                        if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                    }
                }

                throw new IOException("无法为课件生成唯一的副本名称。");
            }
            finally
            {
                if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            }
        }

        private static string GetExistingCoursewarePath(string documentPath)
        {
            if (string.IsNullOrWhiteSpace(documentPath))
                throw new ArgumentException("必须指定课件路径。", "documentPath");

            string fullPath = Path.GetFullPath(documentPath);
            if (!string.Equals(Path.GetExtension(fullPath), ".wboard", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("只能管理 .wboard 课件文件。", "documentPath");
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("找不到要管理的课件。", fullPath);
            return fullPath;
        }

        private static string NormalizeName(string value)
        {
            string name = (value ?? string.Empty).Trim();
            if (name.EndsWith(".wboard", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - ".wboard".Length);
            name = name.Trim().TrimEnd('.', ' ');

            if (name.Length == 0 || name == "." || name == ".." ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0)
                throw new ArgumentException("课件名称不能为空，也不能包含路径或文件名中的非法字符。", "newName");
            if (name.Length > 180)
                throw new ArgumentException("课件名称过长，请使用 180 个字符以内的名称。", "newName");

            int dotIndex = name.IndexOf('.');
            string baseSegment = (dotIndex >= 0 ? name.Substring(0, dotIndex) : name).TrimEnd();
            if (ReservedDeviceNames.Contains(baseSegment))
                throw new ArgumentException("课件名称不能使用系统保留的设备名称。", "newName");

            return name;
        }
    }
}
