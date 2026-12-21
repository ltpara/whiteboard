using ClassroomAi.Core.Resources;
using LLama;
using LLama.Common;
using LLama.Native;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ClassroomAi.Llm
{
    /// <summary>
    /// Execution device preference for local GGUF inference via LLamaSharp.
    /// </summary>
    public enum LlamaAcceleratorMode
    {
        /// <summary>
        /// Prefer GPU acceleration (Vulkan) when available and automatically fall back to CPU
        /// if no supported GPU is present or VRAM allocation fails.
        /// </summary>
        Auto = 0,

        /// <summary>
        /// Force pure CPU inference without offloading layers to any GPU.
        /// </summary>
        CpuOnly = 1
    }

    /// <summary>
    /// Runtime backend device probe result reported by llama.cpp / ggml.
    /// </summary>
    public sealed class LlamaRuntimeDeviceInfo
    {
        public bool SupportsGpuOffload { get; }
        public bool IsGpuBackendLoaded { get; }
        public string BackendKind { get; }
        public string PrimaryGpuDeviceName { get; }
        public IReadOnlyList<string> BackendDevices { get; }

        public LlamaRuntimeDeviceInfo(
            bool supportsGpuOffload,
            bool isGpuBackendLoaded,
            string backendKind,
            string primaryGpuDeviceName,
            IReadOnlyList<string> backendDevices)
        {
            SupportsGpuOffload = supportsGpuOffload;
            IsGpuBackendLoaded = isGpuBackendLoaded;
            BackendKind = backendKind ?? "CPU";
            PrimaryGpuDeviceName = primaryGpuDeviceName;
            BackendDevices = backendDevices ?? Array.Empty<string>();
        }
    }

    /// <summary>
    /// Effective execution details for a loaded local GGUF model instance.
    /// </summary>
    public sealed class LlamaModelExecutionInfo
    {
        public bool IsUsingGpu { get; }
        public string BackendKind { get; }
        public string DeviceName { get; }
        public int GpuLayerCount { get; }
        public bool FellBackToCpu { get; }
        public string FallbackReason { get; }
        public IReadOnlyList<string> AvailableDevices { get; }
        public string Summary { get; }

        public LlamaModelExecutionInfo(
            bool isUsingGpu,
            string backendKind,
            string deviceName,
            int gpuLayerCount,
            bool fellBackToCpu,
            string fallbackReason,
            IReadOnlyList<string> availableDevices)
        {
            IsUsingGpu = isUsingGpu;
            BackendKind = backendKind ?? "CPU";
            DeviceName = deviceName ?? "CPU";
            GpuLayerCount = gpuLayerCount;
            FellBackToCpu = fellBackToCpu;
            FallbackReason = fallbackReason ?? string.Empty;
            AvailableDevices = availableDevices ?? Array.Empty<string>();

            if (isUsingGpu)
            {
                string layerText = gpuLayerCount >= LlamaBackendRuntime.AllGpuLayersSentinel
                    ? "all"
                    : gpuLayerCount.ToString();
                Summary = $"{BackendKind} ({DeviceName}, gpuLayers={layerText})";
            }
            else if (fellBackToCpu && !string.IsNullOrWhiteSpace(FallbackReason))
            {
                Summary = $"CPU (fallback: {FallbackReason})";
            }
            else
            {
                Summary = "CPU";
            }
        }
    }

    /// <summary>
    /// Coordinates LLamaSharp native backend selection (Vulkan GPU preferred with automatic CPU fallback),
    /// serialized model loading across multiple local GGUF services, and VRAM-safe layer count degradation.
    /// </summary>
    public static class LlamaBackendRuntime
    {
        /// <summary>
        /// Sentinel layer count instructing llama.cpp to offload all transformer layers to the GPU.
        /// </summary>
        public const int AllGpuLayersSentinel = 999;

        /// <summary>
        /// Optional environment variable ("auto" | "gpu" | "vulkan" | "cpu") overriding accelerator mode.
        /// </summary>
        public const string DeviceEnvVar = "CLASSROOM_AI_LLM_DEVICE";

        /// <summary>
        /// Optional environment variable (non-negative integer) overriding GPU offload layer count.
        /// </summary>
        public const string GpuLayersEnvVar = "CLASSROOM_AI_LLM_GPU_LAYERS";

        private static readonly object ConfigGate = new object();
        private static readonly object ModelLoadGate = new object();
        private static bool _backendConfigured;
        private static LlamaRuntimeDeviceInfo _cachedDeviceInfo;

        public static LlamaAcceleratorMode ResolveEffectiveMode(
            LlamaAcceleratorMode configuredMode,
            string envOverride = null)
        {
            string raw = envOverride ?? Environment.GetEnvironmentVariable(DeviceEnvVar);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                string normalized = raw.Trim().ToLowerInvariant();
                if (normalized == "cpu" || normalized == "cpuonly" || normalized == "cpu_only" ||
                    normalized == "0" || normalized == "false" || normalized == "off")
                {
                    return LlamaAcceleratorMode.CpuOnly;
                }
                if (normalized == "auto" || normalized == "gpu" || normalized == "vulkan" ||
                    normalized == "1" || normalized == "true" || normalized == "on")
                {
                    return LlamaAcceleratorMode.Auto;
                }
            }
            return configuredMode;
        }

        public static int? ResolveEffectiveGpuLayerOverride(
            int? configuredGpuLayers,
            string envOverride = null)
        {
            string raw = envOverride ?? Environment.GetEnvironmentVariable(GpuLayersEnvVar);
            if (!string.IsNullOrWhiteSpace(raw) &&
                int.TryParse(raw.Trim(), out int parsed) &&
                parsed >= 0)
            {
                return parsed;
            }
            return configuredGpuLayers;
        }

        internal static IReadOnlyList<int> BuildGpuLayerFallbackLadder(
            LlamaAcceleratorMode effectiveMode,
            int? requestedGpuLayers,
            bool gpuAvailable)
        {
            if (effectiveMode == LlamaAcceleratorMode.CpuOnly || !gpuAvailable)
                return new[] { 0 };

            if (requestedGpuLayers.HasValue)
            {
                int requested = Math.Max(0, requestedGpuLayers.Value);
                if (requested == 0)
                    return new[] { 0 };

                var explicitLadder = new List<int>(3) { requested };
                if (requested > 4)
                {
                    int half = requested / 2;
                    if (half > 0 && half < requested)
                        explicitLadder.Add(half);
                }
                explicitLadder.Add(0);
                return explicitLadder;
            }

            return new[] { AllGpuLayersSentinel, 24, 12, 0 };
        }

        internal static LlamaRuntimeDeviceInfo ParseRuntimeDevices(
            bool supportsGpuOffload,
            IReadOnlyList<string> deviceNames)
        {
            var names = new List<string>();
            string primaryGpu = null;
            string backendKind = "CPU";

            if (deviceNames != null)
            {
                foreach (string raw in deviceNames)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    string trimmed = raw.Trim();
                    names.Add(trimmed);

                    if (primaryGpu == null && !IsCpuOnlyDeviceName(trimmed))
                    {
                        primaryGpu = trimmed;
                        backendKind = ClassifyBackendKind(trimmed);
                    }
                }
            }

            bool isGpuLoaded = supportsGpuOffload && !string.IsNullOrEmpty(primaryGpu);
            if (!isGpuLoaded)
            {
                backendKind = "CPU";
                primaryGpu = null;
            }

            return new LlamaRuntimeDeviceInfo(
                supportsGpuOffload,
                isGpuLoaded,
                backendKind,
                primaryGpu,
                names);
        }

        private static bool IsCpuOnlyDeviceName(string name)
        {
            return name.Equals("CPU", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("CPU", StringComparison.OrdinalIgnoreCase) ||
                   name.Equals("BLAS", StringComparison.OrdinalIgnoreCase) ||
                   name.StartsWith("BLAS", StringComparison.OrdinalIgnoreCase) ||
                   name.Equals("Accelerate", StringComparison.OrdinalIgnoreCase);
        }

        private static string ClassifyBackendKind(string deviceName)
        {
            if (deviceName.IndexOf("Vulkan", StringComparison.OrdinalIgnoreCase) >= 0) return "Vulkan";
            if (deviceName.IndexOf("CUDA", StringComparison.OrdinalIgnoreCase) >= 0) return "CUDA";
            if (deviceName.IndexOf("ROCm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                deviceName.IndexOf("HIP", StringComparison.OrdinalIgnoreCase) >= 0) return "ROCm";
            if (deviceName.IndexOf("Metal", StringComparison.OrdinalIgnoreCase) >= 0 ||
                deviceName.IndexOf("MTL", StringComparison.OrdinalIgnoreCase) >= 0) return "Metal";
            if (deviceName.IndexOf("SYCL", StringComparison.OrdinalIgnoreCase) >= 0) return "SYCL";
            return "GPU";
        }

        /// <summary>
        /// Configures LLamaSharp's native library selection once before the first native call.
        /// Vulkan is enabled when <paramref name="mode"/> is <see cref="LlamaAcceleratorMode.Auto"/>,
        /// with automatic fallback to CPU AVX2/AVX/NoAVX runtimes on machines without Vulkan GPU support.
        /// </summary>
        public static void EnsureBackendConfigured(LlamaAcceleratorMode mode)
        {
            LlamaAcceleratorMode effectiveMode = ResolveEffectiveMode(mode);
            lock (ConfigGate)
            {
                if (_backendConfigured || NativeLibraryConfig.LLama.LibraryHasLoaded)
                {
                    _backendConfigured = true;
                    return;
                }

                try
                {
#if NET10_0_OR_GREATER
                    bool allowGpu = effectiveMode != LlamaAcceleratorMode.CpuOnly;
                    NativeLibraryConfig.All
                        .WithVulkan(allowGpu)
                        .WithCuda(false)
                        .WithAutoFallback(true);
#endif
                }
                catch (Exception ex)
                {
                    Trace.WriteLine("LLamaSharp backend configuration skipped: " + ex.Message);
                }
                finally
                {
                    _backendConfigured = true;
                }
            }
        }

        /// <summary>
        /// Probes the loaded llama.cpp native backend to determine whether a GPU device is active.
        /// </summary>
        public static LlamaRuntimeDeviceInfo ProbeActiveDevices()
        {
            lock (ConfigGate)
            {
                if (_cachedDeviceInfo != null)
                    return _cachedDeviceInfo;

                bool supportsOffload = false;
                var devices = new List<string>();
                try
                {
                    supportsOffload = NativeApi.llama_supports_gpu_offload();
                    ulong count = (ulong)NativeApi.ggml_backend_dev_count();
                    ulong bounded = Math.Min(count, 64UL);
                    for (ulong i = 0; i < bounded; i++)
                    {
                        IntPtr dev = NativeApi.ggml_backend_dev_get((nuint)i);
                        if (dev == IntPtr.Zero) continue;
                        string name = ReadUtf8ZString(NativeApi.ggml_backend_dev_name(dev));
                        if (!string.IsNullOrWhiteSpace(name))
                            devices.Add(name);
                    }
                }
                catch (Exception ex)
                {
                    Trace.WriteLine("LLamaSharp GPU device probe fell back to CPU: " + ex.Message);
                }

                _cachedDeviceInfo = ParseRuntimeDevices(supportsOffload, devices);
                Trace.WriteLine(
                    $"LLamaSharp backend devices=[{string.Join(", ", _cachedDeviceInfo.BackendDevices)}] " +
                    $"supportsGpuOffload={_cachedDeviceInfo.SupportsGpuOffload} activeGpu={_cachedDeviceInfo.PrimaryGpuDeviceName ?? "none"}");
                return _cachedDeviceInfo;
            }
        }

        /// <summary>
        /// Loads a GGUF model and validates context allocation with automatic VRAM fallback.
        /// Serializes concurrent model loads within the same process so multiple models do not race for VRAM.
        /// </summary>
        internal static LLamaWeights LoadModelWithFallback(
            string modelPath,
            uint contextSize,
            int threads,
            LlamaAcceleratorMode configuredMode,
            int? configuredGpuLayers,
            bool retainInitialContext,
            out ModelParams effectiveParameters,
            out LLamaContext initialContext,
            out LlamaModelExecutionInfo executionInfo)
        {
            if (string.IsNullOrWhiteSpace(modelPath))
                throw new ArgumentException("Model path is required.", nameof(modelPath));

            LlamaAcceleratorMode effectiveMode = ResolveEffectiveMode(configuredMode);
            int? effectiveGpuLayers = ResolveEffectiveGpuLayerOverride(configuredGpuLayers);

            EnsureBackendConfigured(effectiveMode);

            lock (ModelLoadGate)
            {
                LlamaRuntimeDeviceInfo deviceInfo = ProbeActiveDevices();
                IReadOnlyList<int> ladder = BuildGpuLayerFallbackLadder(
                    effectiveMode, effectiveGpuLayers, deviceInfo.IsGpuBackendLoaded);

                bool wantedGpu = effectiveMode != LlamaAcceleratorMode.CpuOnly &&
                                 (!effectiveGpuLayers.HasValue || effectiveGpuLayers.Value > 0);
                string lastGpuFailure = wantedGpu && !deviceInfo.IsGpuBackendLoaded
                    ? "no Vulkan GPU device available"
                    : string.Empty;

                for (int i = 0; i < ladder.Count; i++)
                {
                    int candidateLayers = ladder[i];
                    var candidateParams = new ModelParams(modelPath)
                    {
                        ContextSize = contextSize,
                        Threads = threads,
                        BatchThreads = threads,
                        GpuLayerCount = candidateLayers
                    };

                    LLamaWeights weights = null;
                    LLamaContext probeContext = null;
                    try
                    {
                        weights = LLamaWeights.LoadFromFile(candidateParams);

                        // Validate KV cache allocation on the selected device; VRAM OOM frequently surfaces
                        // during context creation rather than weight loading.
                        if (candidateLayers > 0 || retainInitialContext)
                        {
                            probeContext = weights.CreateContext(candidateParams);
                        }

                        if (!retainInitialContext && probeContext != null)
                        {
                            probeContext.Dispose();
                            probeContext = null;
                        }

                        effectiveParameters = candidateParams;
                        initialContext = probeContext;

                        bool usingGpu = candidateLayers > 0 && deviceInfo.IsGpuBackendLoaded;
                        bool fellBackToCpu = !usingGpu && wantedGpu;
                        executionInfo = new LlamaModelExecutionInfo(
                            isUsingGpu: usingGpu,
                            backendKind: usingGpu ? deviceInfo.BackendKind : "CPU",
                            deviceName: usingGpu ? deviceInfo.PrimaryGpuDeviceName : "CPU",
                            gpuLayerCount: usingGpu ? candidateLayers : 0,
                            fellBackToCpu: fellBackToCpu,
                            fallbackReason: fellBackToCpu ? lastGpuFailure : string.Empty,
                            availableDevices: deviceInfo.BackendDevices);

                        Trace.WriteLine(
                            $"LLamaSharp loaded '{Path.GetFileName(modelPath)}' on {executionInfo.Summary} (ctx={contextSize}, threads={threads})");
                        return weights;
                    }
                    catch (Exception ex) when (candidateLayers > 0 &&
                                               !(ex is FileNotFoundException) &&
                                               !(ex is ModelResourceException) &&
                                               !(ex is OperationCanceledException))
                    {
                        try { probeContext?.Dispose(); } catch { }
                        try { weights?.Dispose(); } catch { }

                        lastGpuFailure = $"GPU offload (layers={candidateLayers}) failed: {ex.Message}";
                        Trace.WriteLine($"LLamaSharp {lastGpuFailure}; trying lower offload tier.");
                    }
                    catch
                    {
                        try { probeContext?.Dispose(); } catch { }
                        try { weights?.Dispose(); } catch { }
                        throw;
                    }
                }

                throw new InvalidOperationException("Failed to load local GGUF model: " + modelPath);
            }
        }

        private static string ReadUtf8ZString(IntPtr ptr)
        {
            if (ptr == IntPtr.Zero) return string.Empty;
            int length = 0;
            while (length < 256 && Marshal.ReadByte(ptr, length) != 0)
                length++;
            if (length == 0) return string.Empty;
            byte[] buffer = new byte[length];
            Marshal.Copy(ptr, buffer, 0, length);
            return Encoding.UTF8.GetString(buffer);
        }
    }
}
