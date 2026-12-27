# Privacy policy / 隐私说明

ID6 Mode Tray does not send telemetry, analytics, crash reports or profile data to the project maintainers. The application communicates with the manufacturer's GCUBridge service over local MQTT on `127.0.0.1:13688`. It does not transfer information to other networked systems unless explicitly requested by the user or installer operator.

## 本机通信与数据

- 托盘和命令行读取原厂智控中心的模式状态、自定义配置和配置名称。查询和控制命令通过 M2Mqtt 向本机 GCUBridge 发送。调整参数时，原厂服务会保存并应用设置。
- `%LOCALAPPDATA%\ID6ModeTray` 保存界面设置、配置名称缓存和恢复默认前的备份。每个配置最多保留最近 10 份备份。开机自启动使用当前用户的 Windows Run 注册表项。
- 程序目录中的 `ID6ModeTray.log` 及轮转日志可能包含本地路径、配置名称、控制参数、服务响应和错误信息。程序不会自动上传日志。提交问题前，请遮盖个人路径和其他敏感内容。
- 卸载时会移除指向安装版的自启动项。设置、名称缓存和备份会保留，卸载后可按需手动删除上述数据目录。便携版的日志和残留的轮转日志可手动删除。

## Third parties / 第三方

The bundled [Eclipse Paho M2Mqtt](https://github.com/eclipse/paho.mqtt.m2mqtt) library is used as a local MQTT client. The project runs no remote broker. The manufacturer's Control Center and GCUBridge are separately installed software. Their own data handling is outside this project's control.

点击「智控中心」会启动原厂应用。安装时若选择打开 .NET 下载页面，浏览器会访问 Microsoft。访问项目下载页或主动提交问题时会使用 GitHub。相关服务分别适用 [Microsoft 隐私声明](https://privacy.microsoft.com/privacystatement) 和 [GitHub 隐私声明](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement)。原厂软件的数据处理请查阅所安装版本附带的隐私说明。
