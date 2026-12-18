# Classroom AI translation model notices

The offline translation bundle contains quantized ONNX conversions of two Marian machine-translation models. The model weights are distributed separately from the C# assemblies.

## English to Simplified Chinese

- Original model: Helsinki-NLP/opus-mt-en-zh
- Original model license: Apache License 2.0
- ONNX conversion: Xenova/opus-mt-en-zh, pinned at 67163e6dad4b713c7818f357874163fd8111fde3
- Conversion and quantization changes: the Helsinki-NLP model was converted to ONNX and quantized in the Xenova distribution
- Sources: <https://modelscope.cn/models/Helsinki-NLP/opus-mt-en-zh> and <https://modelscope.cn/models/Xenova/opus-mt-en-zh>

## Chinese to English

- Original model: Helsinki-NLP/opus-mt-zh-en
- Original model license: Creative Commons Attribution 4.0 International
- ONNX conversion: Xenova/opus-mt-zh-en, pinned at 76acd7de3bfc1209bdda1611f1dfef405222584b
- Conversion and quantization changes: the Helsinki-NLP model was converted to ONNX and quantized in the Xenova distribution
- Sources: <https://modelscope.cn/models/Helsinki-NLP/opus-mt-zh-en> and <https://modelscope.cn/models/Xenova/opus-mt-zh-en>

## Runtime components

- ONNX Runtime, version 1.32.0, Microsoft, MIT license. <https://github.com/microsoft/onnxruntime>
- Tokenizers.DotNet, version 1.4.1, Taein Kim, MIT license. Its native library binds Hugging Face Tokenizers, which is distributed under Apache License 2.0. <https://github.com/sappho192/Tokenizers.DotNet> and <https://github.com/huggingface/tokenizers>
- System.Text.Json, version 10.0.16, Microsoft, MIT license. <https://github.com/dotnet/runtime>
- System.IO.Pipelines, version 10.0.16, Microsoft, MIT license. <https://github.com/dotnet/runtime>

The installed application must retain this notice together with the dependency notices included in the corresponding NuGet packages. The original model cards and repository snapshots are the authoritative sources for model attribution and terms.

The starter classroom phrase catalog is empty. Add a phrase only after an English teacher reviews both the source and translation, then set its approval field to approved.
