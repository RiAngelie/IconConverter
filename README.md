# 图标转换（IconConverter）

一个基于 WinUI 3 的 Windows 桌面小工具，用于批量将 PNG / SVG 图标转换为多尺寸 ICO 文件。

## 功能

- 支持 PNG、SVG 输入
- 可同时输出 16 / 24 / 32 / 48 / 64 / 128 / 256 等多种尺寸（可勾选）
- 支持拖拽文件到窗口批量添加
- 可选输出目录，默认输出到源文件所在目录
- 可设置四周留白比例、是否覆盖同名文件
- 批量转换时同名输出自动追加序号，避免互相覆盖
- 支持取消转换、查看实时进度与结果

## 环境要求

- Windows 10 1809（17763）及以上，x64
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Windows App SDK 1.7 运行时（或使用 Visual Studio 构建时自动还原）

## 构建与运行

还原依赖并构建：

```powershell
dotnet build IconConverter.sln -c Release -p:Platform=x64
```

运行应用：

```powershell
dotnet run --project src/IconConverter.App -c Release -p:Platform=x64
```

也可以使用 Visual Studio 2022 打开 `IconConverter.sln`，选择 `x64` 平台后直接运行 `IconConverter.App`。

## 运行测试

```powershell
dotnet test tests/IconConverter.Core.Tests/IconConverter.Core.Tests.csproj
```

## 项目结构

```
src/
  IconConverter.Core/   核心转换逻辑：SVG/PNG 栅格化、ICO 编码、批量转换服务
  IconConverter.App/    WinUI 3 桌面界面
tests/
  IconConverter.Core.Tests/  核心逻辑单元测试
```

## 技术栈

- [.NET 8](https://dotnet.microsoft.com/)
- [WinUI 3 / Windows App SDK](https://learn.microsoft.com/windows/apps/winui/winui3/)
- [SkiaSharp](https://github.com/mono/SkiaSharp) 与 [Svg.Skia](https://github.com/wieslawsoltes/Svg.Skia) 负责图像与 SVG 渲染
- xUnit 单元测试

## 反馈与贡献

欢迎通过 Issue 反馈问题或提出建议，也欢迎提交 Pull Request。
