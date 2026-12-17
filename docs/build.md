# 在 Windows 上构建

[回到首页](../README.md) · [测试范围](validation.md)

仓库使用原生 C#、Java 和 PowerShell。构建过程中无需把配对信息或签名上传到网络。先安装依赖，再从仓库根目录执行。建议使用 Windows x64、PowerShell 7 和 .NET Framework 4.8，确保系统自带的 Framework64 C# 编译器可用。

## 只构建电脑端

```powershell
.\build.ps1 -PCOnly -Stage
```

输出为 `build\candidate\JinTie.exe`。图形资源和图标会从仓库内的绘制脚本自动生成。

## 构建电脑端、APK 和安装助手

下载 JDK 17 及 Android SDK。按下面的相对路径准备工具目录，目录名可以自己指定。Android SDK 需要 platform 34 和 Build Tools 34.0.0。

```text
tools/
├── jdk/
│   └── jdk-17.../bin/             包含 javac.exe、jar.exe 和 keytool.exe
└── android-sdk/
    ├── platforms/android-34/     包含 android.jar 和 framework.aidl
    └── build-tools/34.0.0/       包含 aidl、aapt2、d8、zipalign 和 apksigner
```

```powershell
.\build.ps1 -Tools 'C:\AndroidDev\tools' -Stage
```

也可以预设环境变量 `LINGXI_TOOLS`。带 `-Stage` 输出到 `build\candidate`，省略时输出到 `release`。安装助手在编译时绑定同批次的 APK 与 EXE 哈希，不能混用其他批次的文件。

### 签名与升级

首次完整构建会生成仅供本地开发使用的签名材料，保存在已忽略的 `private` 目录中，口令由当前 Windows 用户的 DPAPI 保护。不要上传该目录。换账号、换电脑或丢失密钥，都可能影响后续签名。

**自编译签名通常与已安装版不同。** 不要为安装测试包卸载有历史数据的正式应用。建议在空白模拟器验证。维护既有发布渠道时，使用 `-SigningDir` 指向仓库之外已有的签名目录，需包含匹配的 `release.p12` 与 `sign.dpapi`，仅在原授权用户环境执行。不要把凭据写进脚本、GitHub Actions 日志或 Issue。

独立分发的开发者应使用自己的应用标识和签名。改标识还要检查 Manifest、Provider、客户端和安装助手内所有相关常量。

### 可选安装助手

一般手动同步不依赖 ADB。若使用安装助手，请从 [Android 官方工具页](https://developer.android.com/tools/releases/platform-tools) 获取可信版本，将匹配的 Windows Platform-Tools 37.0.3 置于输出目录的 `platform-tools` 子目录。主程序和助手旁需有同批次的 APK。工具不匹配时请勿绕过校验。

```powershell
$p = Start-Process -FilePath '.\build\candidate\安装到手机.exe' -ArgumentList '/check' -Wait -PassThru
$p.ExitCode
```

退出码 0 表示离线自检通过，5 表示应用或工具文件缺失、无法校验或不匹配。该命令不会安装应用。

## 运行隔离回归

```powershell
.\tests\Check.ps1
```

使用合成样本及本机回环端口 47831、47832、47841。请确保端口可用。测试涉及本地 DPAPI，需在允许当前用户使用 Windows 加密接口的环境运行。历史与加密传输的结果见本地 `QA-STATUS.md`，图片与路由结果查看终端输出。请勿对外分享可能含本机路径的原始日志。

## 目录

| 路径 | 内容 |
| --- | --- |
| `pc/` | Windows 客户端、安装助手和无线激活 |
| `android/`、`aidl/` | 安卓界面、同步服务和辅助进程通信接口 |
| `res/`、`art/` | 资源定义与内置图形绘制 |
| `tests/` | 桌面端隔离测试与模拟通信 |
| `docs/` | 使用、设计、构建和验证记录 |
