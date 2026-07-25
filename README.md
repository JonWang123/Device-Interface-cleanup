# UsbDeepCleanTool.WinForms

基于 Windows Native API 的 USB 深度清理与调试前端工具。

## 功能概览

- 枚举本机 USB 相关设备
- 识别 ADB、Fastboot、Camera、Microphone
- 生成 Ghost 设备清理计划
- 执行设备节点删除
- 执行注册表残留清理
- 触发 PnP Rescan
- 监控 USB 拓扑变化
- 在目标设备缺失时执行恢复流程

## 技术栈

- .NET Framework 4.8
- WinForms
- SetupAPI
- CfgMgr32
- Microsoft.Win32 Registry

## 项目文件

- `UsbDeepCleanTool.WinForms.csproj`
- `Program.cs`
- `MainForm.cs`
- `NativeMethods.cs`
- `UsbDeviceInfo.cs`
- `UsbRuleEngine.cs`
- `UsbRegistryDeepCleaner.cs`
- `UsbCleanupService.cs`
- `UsbRecoveryWorkflow.cs`
- `UsbHealthMonitor.cs`
- `app.manifest`

## 编译方法

### 方式 1：Visual Studio

1. 用 Visual Studio 打开 `UsbDeepCleanTool.WinForms.csproj`
2. 确认目标框架为 `.NET Framework 4.8`
3. 建议以管理员身份运行 Visual Studio
4. 选择 `Debug | x64` 或 `Release | x64`
5. 执行生成

### 方式 2：命令行

```bat
cd /d "c:\Users\zhijun.wang\Desktop\usb control\UsbDeepCleanTool.WinForms"
msbuild UsbDeepCleanTool.WinForms.csproj /p:Configuration=Release
```

## 运行方法

```bat
cd /d "c:\Users\zhijun.wang\Desktop\usb control\UsbDeepCleanTool.WinForms\bin\Release"
UsbDeepCleanTool.WinForms.exe
```

## 调试建议

- 先以管理员身份启动 IDE
- 首次运行先点击“扫描”
- 再点击“生成计划”确认候选项
- 确认后再勾选“我确认允许真正执行删除”
- 最后再执行“清理”
- 长时间场景可启用“开始监控”

## 安全说明

- 默认保护 Hub、Controller、Composite 父设备
- 默认保护 HID、键盘、鼠标类设备
- 深度注册表清理可能删除与设备相关的历史残留项
- 建议先在测试机验证，再用于正式长时间自动化环境

## 常见问题

### 1. 程序启动后清理失败

通常是因为没有管理员权限。请确认：
- Visual Studio 以管理员身份运行
- 程序清单已启用管理员权限
- 系统没有安全策略拦截注册表或设备移除操作

### 2. 编译报找不到 .NET Framework 4.8

请安装：
- .NET Framework 4.8 Developer Pack
- Visual Studio 的 .NET 桌面开发工作负载

### 3. 看不到设备

请确认：
- DUT 已连接
- 设备已被 Windows 正确枚举
- 对应驱动正常
- 不是被保护过滤规则排除了

## 后续建议

后续可继续扩展：
- 导出 CSV / JSON 快照
- 黑白名单配置
- 更细的 Android VID/PID 规则
- 自动恢复日志落盘
- 分组视图与设备详情面板