# 在席 VistaFocus 1.2

面向 Windows 10/11 x64 的独立桌面程序。用普通 RGB 摄像头查看人体存在状态，并在九点校准后查看大致注视区域。程序用两个人工智能模型在本机处理画面，画面和校准样本只在内存中使用。

## 1920 × 480 副屏

启动时会识别 1920 × 480 的非主屏并铺满。如果副屏暂未连接，会打开普通窗口。连接后点击 **副屏全屏** 或按 F11 可切换，按 Esc 或点击 **窗口模式** 可恢复。界面中央的大字显示在席状态，摄像头栏保留不超过 212 × 120 像素的采样预览。九点校准和隐私遮挡使用主屏。

## 采样和锁屏行为

- 每隔 10 秒启动一次采样。从读到第一帧起采集约 1 秒，随后释放摄像头，再分析帧。设备冷启动和释放本身的耗时由驱动决定，摄像头指示灯可能比有效采样时间多亮一小段。画面栏显示的是上次采样的快照。程序遇到摄像头驱动超时会回收采集进程，并在后续采样窗口尝试重新连接。
- **锁屏回席亮屏**默认打开。锁屏期间请求保持系统运行，显示器可以熄灭。确认离席后，下一次有效采样发现有人时，短暂请求亮屏，并在主界面保留检测时间。Windows 登录验证照常。设备驱动必须允许锁屏期间读取 RGB 摄像头。整机休眠、相机关闭或 Windows 禁止锁屏取流时，需要由硬件和系统提供唤醒。 [Windows 电源请求](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-setthreadexecutionstate) · [Windows 接近唤醒](https://learn.microsoft.com/en-us/windows-hardware/design/device-experiences/sensors-presence-wake-on-approach)
- 新增 **多人提醒**、**多人时遮挡主屏**和 **20 分钟休息提醒**，默认关闭。前两者检查一次采样里有无多张人脸。遮挡出现后可按 Esc 或点击恢复显示。休息提醒按持续在席累计。多人检测无法判断身份、视线或肩窥意图。

## 运行打包版

完整解压 Windows ZIP，再双击 `VistaFocus.exe`。`_internal` 包含模型、Python 和依赖库，需与 EXE 放在同一目录。运行不需要 Glance、OEM 授权、Python 安装或在线下载模型。

1. 选择摄像头编号和后端，点击 **启动检测**。可从编号 0、DirectShow 开始。若打开失败或画面来自错误设备，停止后换编号或后端。编号的顺序由各后端枚举。
2. 完成首次采样后可点击 **九点校准**。依次看住圆点并按空格，等待下一个采样窗口结束后再移动视线。九个点各用一个窗口，顺利时约需一分半钟。Esc 可取消。估计坐标按校准屏幕宽高表示。改变摄像头位置或调整显示器后需要重校准。
3. **离席锁屏**和**在席保持唤醒**默认关闭。自动锁屏需先确认有人在席，随后多次有效采样均无人，并且键鼠至少闲置 3 秒。实际锁屏时间会受 10 秒采样节奏影响。最小化时继续运行，关闭或停止检测会释放摄像头和电源请求。

视线点用于区域级估计。背光、侧脸、眼镜反光和距离变化均会影响结果。存在检测的范围是摄像头视野内，其判定目标是“至少一人可见”。校准留一偏差用于筛掉明显不良的采样，不能代替真实精度测量。

## 阅读和构建源码

从 `tracking.py` 的 `CameraWorker` 和 `capture_window` 阅读采样调度与摄像头生命周期，再读 `Vision.infer`、`measure_gaze`、`GazeCalibration`。 `sensing.py` 中有离席和回席状态机，`windows.py` 封装显示器、会话状态与电源请求，`dashboard.py` 实现仪表盘组件，`app.py` 把这些逻辑接到界面。

使用 Windows x64 Python 3.13，在项目目录执行以下命令。先运行模型下载脚本，从 MediaPipe 获取两份公开模型并校验 SHA-256。Git 仓库不内置模型文件。

```powershell
.\get-models.ps1
py -3.13 -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements-build.txt
.\.venv\Scripts\python.exe app.py
.\build.ps1 -Python (Resolve-Path .\.venv\Scripts\python.exe)
```

构建产物位于 `build/dist/VistaFocus`。打包时使用 PyInstaller 的目录模式，分发时保留整个目录。

运行包与模型的来源和许可记录见 [THIRD-PARTY.md](THIRD-PARTY.md)。
