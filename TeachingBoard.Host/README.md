# TeachingBoard.Host — 第三方 WPF 白板第一阶段集成指南

`TeachingBoard.Host.exe` 是面向第三方 WPF 白板的**独立板中板（Mini-Whiteboard）宿主进程**，完整内置三大教学模块：
- **🧊 立体几何 (`solid`)**：3D 交互旋转、截面切割、平面展开、三视图、手绘识别、高清截图卡片
- **📈 函数图像 (`function`)**：交互式函数参数调节工作台、多曲线动态坐标系卡片、高清截图卡片
- **🤖 AI 英语外教 (`tutor`)**：右侧停靠外教窗口、本地/在线对话、发音评测、交互式翻面单词闪卡、课堂总结卡片
- **✏️ 板中板公共画板**：自由拖动/缩放卡片、荧光笔/彩笔/橡皮擦批注、撤销/清空、亮色白板/暗色黑板切换

## 为什么采用独立进程（单实例 + IPC）方案？
1. **零侵入第三方白板**：第三方白板无需改造画布、文档模型或引入任何 NuGet 依赖，只需加 **3 个按钮**。
2. **零版本与架构冲突**：无论第三方白板是 `.NET Framework 4.x` 还是 `.NET 6/8`，也不论其是 `x86` 还是 `x64`，均可无缝调用 `x64` 进程中的 ONNX / Sherpa / Vosk / LLamaSharp 本地推理引擎。
3. **体验接近原生子窗口**：通过 `--owner <HWND>` 绑定 `GWLP_HWNDPARENT`，板中板自动保持在第三方白板之上且随主窗口最小化/恢复；单实例命名管道 IPC 保证重复点击按钮毫秒级切换模块，不重复拉起进程。

---

## 1. 部署目录结构

将 `TeachingBoard.Host` 的 x64 编译输出完整放入第三方白板安装目录下的 `TeachingBoard\` 子目录：

```text
ThirdPartyWhiteboard\
├── ThirdPartyWhiteboard.exe
└── TeachingBoard\
    ├── TeachingBoard.Host.exe
    ├── SolidGeometry.Core.dll / SolidGeometry.Wpf.dll
    ├── FunctionGraph.Core.dll / FunctionGraph.Wpf.dll
    ├── ClassroomAi.*.dll
    ├── TutorHost\                (ClassroomAi.ConsoleHost.exe 及运行时)
    ├── Models\Translation\       (可选：本地 Marian 翻译模型)
    └── onnxruntime.dll / sherpa-onnx-c-api.dll / ...
```

---

## 2. 第三方 WPF 白板 3 按钮接入代码（3 分钟完成）

### 第 1 步：复制辅助类
将本目录下的 `Integration\TeachingBoardLauncher.cs` 直接复制到第三方 WPF 白板项目中（零额外依赖）。

### 第 2 步：在工具栏 XAML 添加 3 个入口按钮
```xml
<StackPanel Orientation="Horizontal" Margin="8,0">
    <Button Content="🧊 立体几何" Click="OpenSolidGeometry_Click" Margin="4,0" Padding="10,4"/>
    <Button Content="📈 函数" Click="OpenFunctionGraph_Click" Margin="4,0" Padding="10,4"/>
    <Button Content="🤖 AI 外教" Click="OpenAiTutor_Click" Margin="4,0" Padding="10,4"/>
</StackPanel>
```

### 第 3 步：在主窗口代码后置绑定事件
```csharp
using System;
using System.Windows;
using ThirdPartyWhiteboard.Integration;

public partial class MainWindow : Window
{
    private readonly TeachingBoardLauncher _teachingBoard = new TeachingBoardLauncher();

    private void OpenSolidGeometry_Click(object sender, RoutedEventArgs e)
        => _teachingBoard.OpenSolidGeometry(this);

    private void OpenFunctionGraph_Click(object sender, RoutedEventArgs e)
        => _teachingBoard.OpenFunctionGraph(this);

    private void OpenAiTutor_Click(object sender, RoutedEventArgs e)
        => _teachingBoard.OpenAiTutor(this, topic: "Daily English");

    protected override void OnClosed(EventArgs e)
    {
        _teachingBoard.Shutdown();
        base.OnClosed(e);
    }
}
```

---

## 3. 命令行参数说明

| 参数 | 说明 | 示例 |
| --- | --- | --- |
| `--mode <solid\|function\|tutor>` | 启动或切换至指定模块 | `--mode solid` |
| `--owner <HWND>` | 第三方白板主窗口句柄（十进制 `Int64`），用于绑定窗口层级 | `--owner 1314520` |
| `--topic <text>` | 传递给 AI 外教的当前课程主题 | `--topic "Unit 3 Travel"` |
| `--models <path>` | 自定义本地 AI 模型根目录 | `--models "D:\AiModels"` |
| `--exit` | 通知已运行的板中板宿主优雅退出 | `--exit` |
