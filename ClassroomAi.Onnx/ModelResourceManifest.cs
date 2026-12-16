using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using ClassroomAi.Core.Translation;

namespace ClassroomAi.Onnx
{
    internal sealed class ModelResourceManifest
    {
        private const string EmbeddedManifestName = "ClassroomAi.Onnx.Resources.manifest.json";
        private static readonly Lazy<ModelResourceManifest> Embedded = new Lazy<ModelResourceManifest>(LoadEmbedded);

        public int SchemaVersion { get; set; }
        public string PackageVersion { get; set; }
        public string TokenizerImplementation { get; set; }
        public string TokenizerNormalization { get; set; }
        public string OnnxRuntimeVersion { get; set; }
        public List<ModelAsset> Assets { get; set; } = new List<ModelAsset>();

        public static IReadOnlyList<ModelAsset> ValidateDirection(string modelDirectory, string directionKey)
        {
            ModelResourceManifest expected = Embedded.Value;
            string manifestPath = Path.Combine(modelDirectory, "manifest.json");
            if (!File.Exists(manifestPath))
                throw new TranslationResourceException("The offline translation manifest is missing from the model directory.");

            ModelResourceManifest installed;
            try
            {
                using (FileStream stream = File.OpenRead(manifestPath))
                    installed = JsonSerializer.Deserialize<ModelResourceManifest>(stream, JsonOptions());
            }
            catch (Exception exception) when (exception is IOException || exception is JsonException)
            {
                throw new TranslationResourceException("The offline translation manifest is unreadable.", exception);
            }

            if (!MatchesExpectedManifest(expected, installed))
                throw new TranslationResourceException("The offline translation manifest does not match the translation module version.");

            List<ModelAsset> directionAssets = expected.Assets
                .Where(asset => string.Equals(asset.Direction, directionKey, StringComparison.Ordinal))
                .ToList();
            if (directionAssets.Count != 5)
                throw new TranslationResourceException("The translation module does not contain a complete manifest for this language direction.");

            string root = Path.GetFullPath(modelDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            foreach (ModelAsset asset in directionAssets)
            {
                string fullPath = Path.GetFullPath(Path.Combine(modelDirectory,
                    asset.Path.Replace('/', Path.DirectorySeparatorChar)));
                if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new TranslationResourceException("The offline translation manifest contains an unsafe model path.");
                VerifyAsset(fullPath, asset);
            }

            return directionAssets;
        }

        public static ModelAsset FindAsset(string directionKey, string fileName)
        {
            return Embedded.Value.Assets.Single(asset =>
                asset.Direction == directionKey && string.Equals(Path.GetFileName(asset.Path), fileName, StringComparison.OrdinalIgnoreCase));
        }

        private static ModelResourceManifest LoadEmbedded()
        {
            Assembly assembly = typeof(ModelResourceManifest).GetTypeInfo().Assembly;
            using (Stream stream = assembly.GetManifestResourceStream(EmbeddedManifestName))
            {
                if (stream == null)
                    throw new InvalidOperationException("The translation module is missing its embedded model manifest.");
                ModelResourceManifest manifest = JsonSerializer.Deserialize<ModelResourceManifest>(stream, JsonOptions());
                if (manifest == null || manifest.SchemaVersion != 1 || manifest.Assets == null)
                    throw new InvalidOperationException("The embedded translation model manifest is invalid.");
                return manifest;
            }
        }

        private static bool MatchesExpectedManifest(ModelResourceManifest expected, ModelResourceManifest installed)
        {
            if (installed == null || installed.SchemaVersion != expected.SchemaVersion ||
                installed.PackageVersion != expected.PackageVersion ||
                installed.TokenizerImplementation != expected.TokenizerImplementation ||
                installed.TokenizerNormalization != expected.TokenizerNormalization ||
                installed.OnnxRuntimeVersion != expected.OnnxRuntimeVersion ||
                installed.Assets == null || installed.Assets.Count != expected.Assets.Count)
                return false;

            var installedAssets = installed.Assets.ToDictionary(asset => asset.Path, StringComparer.Ordinal);
            foreach (ModelAsset expectedAsset in expected.Assets)
            {
                if (!installedAssets.TryGetValue(expectedAsset.Path, out ModelAsset actualAsset) ||
                    actualAsset.Direction != expectedAsset.Direction ||
                    actualAsset.Length != expectedAsset.Length ||
                    !string.Equals(actualAsset.Sha256, expectedAsset.Sha256, StringComparison.OrdinalIgnoreCase) ||
                    actualAsset.Url != expectedAsset.Url)
                    return false;
            }

            return true;
        }

        private static void VerifyAsset(string path, ModelAsset asset)
        {
            if (!File.Exists(path))
                throw new TranslationResourceException("An offline translation model file is missing: " + asset.Path);

            var fileInfo = new FileInfo(path);
            if (fileInfo.Length != asset.Length)
                throw new TranslationResourceException("An offline translation model file has an unexpected size: " + asset.Path);

            string hash;
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha256 = SHA256.Create())
                hash = BitConverter.ToString(sha256.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();

            if (!string.Equals(hash, asset.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new TranslationResourceException("An offline translation model file failed SHA-256 verification: " + asset.Path);
        }

        private static JsonSerializerOptions JsonOptions()
        {
            return new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        }
    }

    internal sealed class ModelAsset
    {
        public string Direction { get; set; }
        public string Path { get; set; }
        public long Length { get; set; }
        public string Sha256 { get; set; }
        public string Url { get; set; }
    }
}
