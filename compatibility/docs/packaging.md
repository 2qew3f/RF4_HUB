# 组件分发

桌面包的 compatibility/bin 只允许 launcher.exe、join.exe、join-config-key.exe。构建使用全新暂存目录，单独复制指定程序和文档。禁止把 .rf4-join、login.bin、用户配置、证书、私钥、数据库或日志打进组件包。保留 LICENSE。

服务包在装配阶段生成自己的签名配置与证书。玩家只打开 RF4Hub.exe，联机时分享邀请，切勿发送运行过的目录。升级前停服、备份完整 data 目录，不要手工删除 WAL 或 SHM 文件。
