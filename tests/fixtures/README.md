# 历史页面补丁夹具

夹具是由历史版本工具对固定、人工构造的 WeGame 页面源码形状运行 `Patcher.PatchSourceForTesting` 后得到的真实补丁输出；它们不是从真实客户端缓存提取的页面，因此只验证历史补丁识别与升级逻辑，不证明旧页面曾在实机运行。

- V6.16 来源：dist/WeGame喊话自定义工具-v6.16-candidate.exe，文件版本 6.16.0.0，SHA-256 `E77CCF3060ECC604B925C63E6EFEB8E0D4E12ADBF691254AD5DFA1BF8684E867`。
- V6.17 来源：dist/WeGame喊话自定义工具-v6.17.exe，文件版本 6.17.0.0，SHA-256 `921052BFF695A551750095B3D4C36CB597D11988A37E821E8BC72E337376F5D0`。
- 测试运行时只读取本目录源码夹具，不再加载或执行历史 EXE。

