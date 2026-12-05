# 第三方组件

运行包包含 Python、Tk、NumPy、OpenCV、Pillow、MediaPipe Tasks 及其运行所需组件。适用的随包许可证位于 `licenses`，构建工具为 PyInstaller。 [MediaPipe](https://pypi.org/project/mediapipe/0.10.35/) · [OpenCV wheel](https://pypi.org/project/opencv-contrib-python/4.13.0.92/) · [PyInstaller 打包许可](https://www.pyinstaller.org/en/stable/license.html)

模型文件来自 Google MediaPipe 官方模型下载，文件原样纳入运行包。

| 模型文件 | SHA-256 | 上游 |
| --- | --- | --- |
| `face_landmarker.task` | `64184e229b263107bc2b804c6625db1341ff2bb731874b0bcc2fe6544e0bc9ff` | [模型](https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/1/face_landmarker.task) · [说明](https://developers.google.com/edge/mediapipe/solutions/vision/face_landmarker) |
| `pose_landmarker_lite.task` | `59929e1d1ee95287735ddd833b19cf4ac46d29bc7afddbbf6753c459690d574a` | [模型](https://storage.googleapis.com/mediapipe-models/pose_landmarker/pose_landmarker_lite/float16/1/pose_landmarker_lite.task) · [说明](https://developers.google.com/edge/mediapipe/solutions/vision/pose_landmarker) |

应用代码不实现联网或录制。Google 对 MediaPipe Tasks 的说明指出，输入图像在设备上处理，SDK 可能发送使用和性能指标。 [MediaPipe Tasks 隐私说明](https://developers.google.com/edge/mediapipe/solutions/privacy)
