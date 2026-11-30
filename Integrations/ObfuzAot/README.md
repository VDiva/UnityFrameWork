# Obfuz 4.0 AOT 启动修复

UnityFrameWork 已内置 Obfuz 4.0。插件和生成的加密虚拟机位于 `Assets/FrameWork/Plugins`，与 HybridCLR 共用编辑器的 `dnlib.dll`。静态解密器在首次调用时从 `Resources/Obfuz/defaultStaticSecretKey` 加载密钥，因此可以在业务入口之前解密启动回调中的常量。

## 框架内使用

框架默认关闭 Obfuz 的自动混淆。准备无代码热更新的 AOT 客户端时，在 Unity 的 Obfuz 设置中启用 **Build Pipeline Settings → Enable**，然后重新构建客户端。模板已提供默认生成文件和密钥资源。若调整 Obfuz 的密钥或虚拟机参数，请通过 Obfuz 菜单重新生成相应产物。

此配置的构建回调处理 Unity Player 中的 `HotUpdate` 程序集。框架独立发布的 HybridCLR 热更新 DLL 采用 `CompilePlayerScripts` 流程。

## 同步到已有 Obfuz 的项目

本目录保留可单独应用的运行时和程序集引用。将 `EncryptionService.cs` 合并到 Obfuz 4.0 的同名运行时文件，再将现有 `GeneratedEncryptionVirtualMachine.cs` 所在目录的程序集引用改为 `Obfuz.Runtime`。项目应使用自己生成的 `Assets/Resources/Obfuz/defaultStaticSecretKey.bytes`，然后重建客户端。
