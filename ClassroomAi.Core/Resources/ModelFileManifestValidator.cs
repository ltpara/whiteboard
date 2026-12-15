using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace ClassroomAi.Core.Resources
{
    public static class ModelFileManifestValidator
    {
        public static void ValidateDirectory(string modelDirectory)
        {
            if (string.IsNullOrWhiteSpace(modelDirectory))
                throw new ArgumentException("A model resource directory is required.", nameof(modelDirectory));

            string rootPath = Path.GetFullPath(modelDirectory);
            string manifestPath = Path.Combine(rootPath, "manifest.json");
            if (!Directory.Exists(rootPath) || !File.Exists(manifestPath))
                throw new ModelResourceException("The offline model package or its manifest is missing.");

            try
            {
                using (FileStream manifestStream = File.OpenRead(manifestPath))
                using (JsonDocument document = JsonDocument.Parse(manifestStream))
                {
                    if (!document.RootElement.TryGetProperty("schemaVersion", out JsonElement schemaVersion) ||
                        !schemaVersion.TryGetInt32(out int version) || version != 1)
                        throw new ModelResourceException("The offline model manifest version is unsupported.");
                    if (!document.RootElement.TryGetProperty("files", out JsonElement files) ||
                        files.ValueKind != JsonValueKind.Array || files.GetArrayLength() == 0)
                        throw new ModelResourceException("The offline model manifest contains no file entries.");

                    string normalizedRoot = rootPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    foreach (JsonElement entry in files.EnumerateArray())
                    {
                        string relativePath = ReadString(entry, "path");
                        string expectedHash = ReadString(entry, "sha256");
                        if (!entry.TryGetProperty("size", out JsonElement sizeValue) || !sizeValue.TryGetInt64(out long expectedSize))
                            throw new ModelResourceException("The offline model manifest has an invalid file size entry.");
                        if (expectedSize < 0 || expectedHash.Length != 64)
                            throw new ModelResourceException("The offline model manifest contains an invalid file entry.");

                        string candidatePath = Path.GetFullPath(Path.Combine(rootPath, relativePath));
                        if (!candidatePath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
                            throw new ModelResourceException("The offline model manifest contains a path outside its package directory.");
                        ValidateFile(candidatePath, expectedSize, expectedHash);
                    }
                }
            }
            catch (ModelResourceException)
            {
                throw;
            }
            catch (Exception exception) when (exception is IOException || exception is JsonException ||
                                               exception is UnauthorizedAccessException || exception is FormatException)
            {
                throw new ModelResourceException("The offline model manifest is invalid or could not be read.", exception);
            }
        }

        private static void ValidateFile(string filePath, long expectedSize, string expectedHash)
        {
            if (!File.Exists(filePath))
                throw new ModelResourceException("The offline model package is missing a required file.");
            var fileInfo = new FileInfo(filePath);
            if (fileInfo.Length != expectedSize)
                throw new ModelResourceException("An offline model file has an unexpected size.");

            using (FileStream stream = File.OpenRead(filePath))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(stream);
                string actualHash = BitConverter.ToString(digest).Replace("-", string.Empty)
                    .ToLowerInvariant();
                if (!string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
                    throw new ModelResourceException("An offline model file failed SHA-256 validation.");
            }
        }

        private static string ReadString(JsonElement parent, string name)
        {
            if (!parent.TryGetProperty(name, out JsonElement value) || value.ValueKind != JsonValueKind.String)
                throw new ModelResourceException("The offline model manifest is missing a required text field.");
            string result = value.GetString();
            if (string.IsNullOrWhiteSpace(result))
                throw new ModelResourceException("The offline model manifest has an empty required text field.");
            return result;
        }
    }
}
