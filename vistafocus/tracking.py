from contextlib import ExitStack
from dataclasses import dataclass
from multiprocessing import get_context
from pathlib import Path
from threading import Event, Thread
from time import monotonic, sleep

import cv2
import mediapipe as mp
import numpy as np

from sensing import CAPTURE_SECONDS, SAMPLE_INTERVAL, SCAN_INTERVAL, next_scan


MODEL_DIR = Path(__file__).resolve().parent / "models"
CAMERA_APIS = {"DirectShow": cv2.CAP_DSHOW, "Media Foundation": cv2.CAP_MSMF}
TARGETS = tuple((x, y) for y in (0.14, 0.50, 0.86) for x in (0.12, 0.50, 0.88))
VISION = mp.tasks.vision
CAMERA_START_TIMEOUT = 2.5
CAMERA_REPLY_TIMEOUT = 4.5


@dataclass(frozen=True)
class GazeCalibration:
    center: np.ndarray
    scale: np.ndarray
    weights: np.ndarray
    error: float

    @classmethod
    def fit(cls, samples):
        values = np.asarray(samples, dtype=float)
        if values.shape != (len(TARGETS), 4) or not np.isfinite(values).all():
            raise ValueError("校准样本不完整。")
        center = values.mean(axis=0)
        spread = values.std(axis=0)
        if max(spread[0:3:2]) < 0.005 or max(spread[1:4:2]) < 0.005:
            raise ValueError("视线样本变化太小。请依次看向每个圆点并重试。")
        scale = np.maximum(spread, [0.008, 0.008, 0.08, 0.08])
        inputs = np.column_stack((np.ones(len(TARGETS)), (values - center) / scale))
        targets = np.asarray(TARGETS)
        penalty = np.diag([0.0, 0.18, 0.18, 0.65, 0.65])
        weights = np.linalg.solve(inputs.T @ inputs + penalty, inputs.T @ targets)
        # Leave each target out once to estimate whether calibration generalizes.
        errors = []
        for index in range(len(TARGETS)):
            others = np.arange(len(TARGETS)) != index
            train = inputs[others]
            held_out = np.linalg.solve(train.T @ train + penalty, train.T @ targets[others])
            errors.append(np.linalg.norm(inputs[index] @ held_out - targets[index]))
        error = float(np.sqrt(np.mean(np.square(errors))))
        if error > 0.26:
            raise ValueError("校准位置的偏差过大。请坐稳、改善光线并重试。")
        return cls(center, scale, weights, error)

    def predict(self, features):
        inputs = (np.asarray(features) - self.center) / self.scale
        return np.r_[1.0, inputs] @ self.weights


def measure_eye(points, first, last, upper, lower, iris):
    axis = points[last] - points[first]
    width = np.linalg.norm(axis)
    if width < 12.0:
        return None
    horizontal = axis / width
    vertical = np.array([-horizontal[1], horizontal[0]])
    aperture = (points[lower] - points[upper]) @ vertical / width
    if aperture < 0.074:
        return None
    offset = (points[iris] - (points[first] + points[last]) * 0.5) / width
    return offset @ horizontal, offset @ vertical


def measure_gaze(face, matrix, width, height):
    if len(face) < 478 or matrix is None:
        return None
    # The model reports x and y normalized by different frame dimensions.
    points = np.array([(p.x * width, p.y * height) for p in face])
    left = measure_eye(points, 33, 133, 159, 145, 468)
    right = measure_eye(points, 362, 263, 386, 374, 473)
    if left is None or right is None:
        return None
    direction = matrix[:3, 2]
    yaw = np.arctan2(direction[0], direction[2])
    pitch = np.arctan2(direction[1], np.hypot(direction[0], direction[2]))
    features = np.array([*(np.mean([left, right], axis=0)), yaw, pitch])
    if not np.isfinite(features).all() or abs(yaw) > 0.68 or abs(pitch) > 0.59:
        return None
    return features


def valid_pose(poses):
    # Require visible in-frame shoulders or hips with a minimum separation.
    for pose in poses:
        for first, second in ((11, 12), (23, 24)):
            a, b = pose[first], pose[second]
            if all(p.visibility >= 0.62 and 0.0 <= p.x <= 1.0 and 0.0 <= p.y <= 1.0
                   for p in (a, b)) and np.hypot(a.x - b.x, a.y - b.y) >= 0.055:
                return True
    return False


@dataclass(frozen=True)
class Scan:
    started: float
    rgb: np.ndarray | None = None
    evidence: bool | None = None
    source: str = ""
    gaze_samples: tuple = ()
    faces: int = 0
    valid_frames: int = 0
    detail: str = ""

    @property
    def gaze(self):
        return np.median(self.gaze_samples, axis=0) if self.gaze_samples else None


@dataclass(frozen=True)
class FrameEvidence:
    face_count: int = 0
    body: bool = False
    gaze: np.ndarray | None = None


class Vision:
    def __init__(self, stack):
        self.face = stack.enter_context(VISION.FaceLandmarker.create_from_options(
            VISION.FaceLandmarkerOptions(
                base_options=mp.tasks.BaseOptions(
                    model_asset_path=str(MODEL_DIR / "face_landmarker.task")),
                running_mode=VISION.RunningMode.IMAGE,
                num_faces=2,
                output_facial_transformation_matrixes=True,
            )
        ))
        self.pose = stack.enter_context(VISION.PoseLandmarker.create_from_options(
            VISION.PoseLandmarkerOptions(
                base_options=mp.tasks.BaseOptions(
                    model_asset_path=str(MODEL_DIR / "pose_landmarker_lite.task")),
                running_mode=VISION.RunningMode.IMAGE,
                num_poses=1,
            )
        ))
    def infer(self, rgb):
        sample = rgb[::12, ::12]
        dark_or_uniform = sample.mean() < 12 or sample.std(axis=(0, 1)).max() < 3
        if dark_or_uniform:
            return None
        image = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb)
        result = self.face.detect(image)
        count = len(result.face_landmarks)
        if count == 0:
            return FrameEvidence(body=valid_pose(self.pose.detect(image).pose_landmarks))
        if count > 1 or not result.facial_transformation_matrixes:
            return FrameEvidence(face_count=count)
        height, width = rgb.shape[:2]
        gaze = measure_gaze(result.face_landmarks[0], result.facial_transformation_matrixes[0],
                            width, height)
        return FrameEvidence(face_count=count, gaze=gaze)


def summarize(started, frames, vision):
    valid = []
    preview = frames[-1] if frames else None
    for rgb in frames:
        evidence = vision.infer(rgb)
        if evidence is not None:
            valid.append(evidence)
            preview = rgb
    if not valid:
        detail = "画面过暗或近乎纯色" if frames else "采样窗口内未收到摄像头画面"
        return Scan(started, rgb=preview, detail=detail)
    faces = 2 if sum(item.face_count >= 2 for item in valid) >= 2 else max(
        int(item.face_count > 0) for item in valid)
    body = any(item.body for item in valid)
    evidence = True if faces or body else (False if len(valid) >= 2 else None)
    gaze = tuple(item.gaze for item in valid if item.gaze is not None) if faces < 2 else ()
    source = "人脸" if faces else ("人体姿态" if body else "")
    detail = "有效帧不足，等待下次采样" if evidence is None else ""
    return Scan(started, preview, evidence, source, gaze, faces, len(valid), detail)


def capture_window(index, api):
    camera = cv2.VideoCapture()
    frames = []
    try:
        start_deadline = monotonic() + CAMERA_START_TIMEOUT
        if not camera.open(index, api):
            raise RuntimeError("摄像头打开失败。将自动重试，可检查权限、设备占用或切换后端。")
        deadline = start_deadline
        next_sample = 0.0
        while monotonic() < deadline:
            ok, frame = camera.read()
            now = monotonic()
            if not ok or frame is None or not frame.size:
                sleep(min(0.02, max(0.0, deadline - now)))
                continue
            if not frames:
                deadline = now + CAPTURE_SECONDS
            if now >= deadline:
                break
            if now >= next_sample:
                if frame.shape[1] > 800:
                    frame = cv2.resize(frame, (800, round(frame.shape[0] * 800 / frame.shape[1])),
                                       interpolation=cv2.INTER_AREA)
                color = cv2.COLOR_GRAY2RGB if frame.ndim == 2 else cv2.COLOR_BGR2RGB
                frames.append(cv2.cvtColor(frame, color))
                next_sample = now + SAMPLE_INTERVAL
        return frames
    finally:
        camera.release()


def camera_process(connection, index, api):
    """Own the camera in an isolated process so a wedged driver can be reclaimed."""
    with connection:
        try:
            connection.send(("ready", None))
            while connection.recv() == "sample":
                try:
                    frames = capture_window(index, api)
                except (RuntimeError, OSError, cv2.error) as error:
                    connection.send(("error", str(error)))
                else:
                    connection.send(("frames", frames))
        except (EOFError, BrokenPipeError):
            return


class CameraConnection:
    def __init__(self, index, api, stop):
        self.index = index
        self.api = api
        self.stop = stop
        self.connection = None
        self.process = None

    def start(self):
        context = get_context("spawn")
        parent, child = context.Pipe()
        process = context.Process(target=camera_process, args=(child, self.index, self.api),
                                  daemon=True)
        try:
            process.start()
        except BaseException:
            parent.close()
            raise
        finally:
            child.close()
        self.connection = parent
        self.process = process
        try:
            status, _ = self.receive(CAMERA_REPLY_TIMEOUT)
            if status != "ready":
                raise RuntimeError("摄像头采集进程启动失败。")
        except (RuntimeError, EOFError, OSError):
            self.close()
            raise

    def receive(self, timeout):
        deadline = monotonic() + timeout
        while not self.stop.is_set() and monotonic() < deadline:
            if self.connection.poll(min(0.10, max(0.0, deadline - monotonic()))):
                return self.connection.recv()
        raise RuntimeError("摄像头采集超时。已释放设备，下个采样窗口将重新尝试。")

    def sample(self):
        try:
            if self.connection is None:
                self.start()
            self.connection.send("sample")
            status, data = self.receive(CAMERA_REPLY_TIMEOUT)
        except (RuntimeError, EOFError, OSError) as error:
            self.close()
            raise RuntimeError(str(error) or "摄像头进程异常退出，下次采样会重试。") from error
        if status == "error":
            raise RuntimeError(data)
        return data

    def close(self):
        if self.connection is not None:
            self.connection.close()
            self.connection = None
        if self.process is not None:
            self.process.join(0.15)
            if self.process.is_alive():
                self.process.terminate()
                self.process.join()
            self.process.close()
            self.process = None


class CameraWorker:
    def __init__(self, index, backend):
        self.stop = Event()
        self.pause = Event()
        self.latest = None
        self.phase = "loading"
        self.next_start = None
        self.failure = ""
        self.thread = Thread(target=self.run, args=(index, backend), daemon=True)
        self.thread.start()

    def run(self, index, backend):
        try:
            with ExitStack() as stack:
                vision = Vision(stack)
                self.monitor(index, CAMERA_APIS[backend], vision)
        except (RuntimeError, ValueError, OSError, cv2.error) as error:
            self.failure = str(error)
        finally:
            self.phase = "stopped"

    def monitor(self, index, api, vision):
        camera = CameraConnection(index, api, self.stop)
        try:
            self.monitor_windows(camera, vision)
        finally:
            camera.close()

    def monitor_windows(self, camera, vision):
        try:
            camera.start()
        except (RuntimeError, EOFError, OSError):
            # A failed initial helper launch is retried at the first scheduled window.
            pass
        scheduled = monotonic()
        while not self.stop.is_set():
            self.next_start = scheduled
            self.phase = "idle"
            if self.stop.wait(max(0.0, scheduled - monotonic())):
                return
            started = monotonic()
            if started - scheduled >= SCAN_INTERVAL:
                scheduled = started
            if self.pause.is_set():
                scheduled = next_scan(scheduled, started)
                continue
            self.phase = "capture"
            try:
                frames = camera.sample()
            except RuntimeError as error:
                self.latest = Scan(started, detail=str(error))
            else:
                if self.stop.is_set():
                    return
                self.phase = "inference"
                self.latest = summarize(started, frames, vision)
            scheduled = next_scan(scheduled, monotonic())
