# An-Book Windows 版

当前版本为 1.0.0。ZIP 便携包解压后可运行，MSI 安装包为当前用户安装并添加开始菜单入口。

完整解压后双击 `An-Book.exe`。适用于 Windows 10/11 x64，依赖系统的 .NET Framework 4.8 和 Microsoft Edge WebView2 Runtime。程序默认采用正式主题，首次打开为空资料库。

- `Alt + Q` 呼出或隐藏窗口。可在设置里更换组合键。关闭窗口后可从系统托盘呼出，右击托盘图标可退出。
- 新增记录默认未分类。可自行新增分类，也能按标签筛选记录。点击地址、账号或密码可复制对应字段，右侧图标可复制全部。
- 资料库位于 `%LOCALAPPDATA%\Keybox\vault.bin`，由当前 Windows 用户账户加密。同一 Windows 用户打开 An-Book 时会读取已有资料库。
- 换设备时在「导入导出」导出加密备份，另行保存恢复码。新设备选择导入，输入恢复码并选择 `.keybox` 文件。导入合并资料，保留已有同项。恢复码和备份请分开保存。

## 源码构建

以 PowerShell 运行 `Build.ps1 -Dependencies <依赖目录> -BuildFolder <输出目录>`。依赖目录包含解压后的 Microsoft.Web.WebView2 1.0.3537.50（`webview2`）、BouncyCastle.Cryptography 2.6.2（`bouncycastle`）、Lucide UMD 文件（`lucide-local.js`）及对应许可证（`lucide-license.txt`）。

构建 MSI 时，使用 WiX Toolset 3 执行 `candle.exe -arch x64 -dBuildFolder=<程序构建目录> Installer.wxs`，再执行 `light.exe -cultures:zh-cn -o An-Book-1.0.0-Windows-x64.msi Installer.wixobj`。
