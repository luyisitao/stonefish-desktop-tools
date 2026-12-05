from datetime import datetime
from math import ceil
from multiprocessing import freeze_support
import tkinter as tk
from tkinter import ttk
from time import monotonic

import numpy as np

from dashboard import (
    ACCENT, BG, CARD, FOOTER_TEXT, GOLD, INSET, MUTED, TEXT,
    CameraThumbnail, Card, GazeMap, PresenceCard,
    brand_mark, button, label, style_controls, typeface,
)
from sensing import MAX_SCAN_GAP, PresenceTracker, RestTimer, ReturnTracker
from tracking import CAMERA_APIS, TARGETS, CameraWorker, GazeCalibration
from windows import WindowsActions, WindowsDisplays, enable_per_monitor_dpi


class CalibrationWindow:
    def __init__(self, root, finish):
        self.finish = finish
        self.samples = []
        self.started = None
        self.hint = "看住圆点后按空格，保持视线直到下一次采样完成。"
        self.window = tk.Toplevel(root, bg=BG)
        self.window.title("九点视线校准")
        self.window.geometry("+0+0")
        self.window.attributes("-fullscreen", True)
        self.window.attributes("-topmost", True)
        self.window.protocol("WM_DELETE_WINDOW", self.cancel)
        self.canvas = tk.Canvas(self.window, bg=BG, highlightthickness=0)
        self.canvas.pack(fill="both", expand=True)
        self.canvas.bind("<Configure>", lambda event: self.draw())
        self.window.bind("<Escape>", lambda event: self.cancel())
        self.window.bind("<space>", self.begin)
        self.window.focus_force()
        self.draw()

    def draw(self):
        canvas = self.canvas
        w, h = canvas.winfo_width(), canvas.winfo_height()
        u, v = TARGETS[len(self.samples)]
        x, y = u * w, v * h
        canvas.delete("all")
        canvas.create_text(w / 2, 36, text=f"视线校准  {len(self.samples)+1} / 9",
                           fill=TEXT, font=typeface(22, True))
        canvas.create_text(w / 2, h - 34, text=f"{self.hint}    Esc 取消",
                           fill=MUTED, font=typeface(16))
        color = GOLD if self.started is not None else ACCENT
        canvas.create_oval(x - 17, y - 17, x + 17, y + 17, outline=color, width=2)
        canvas.create_oval(x - 4, y - 4, x + 4, y + 4, fill=color, outline="")

    def begin(self, _event):
        if self.started is not None:
            return
        self.started = monotonic()
        self.hint = "等待下一个采样窗口，请继续看住圆点。"
        self.draw()

    def update(self, scan):
        if self.started is None or scan.started < self.started:
            return
        self.started = None
        if len(scan.gaze_samples) < 2:
            self.hint = "双眼有效帧不足，请保持正对摄像头，再按空格采样。"
            self.draw()
            return
        self.samples.append(scan.gaze)
        if len(self.samples) == len(TARGETS):
            try:
                calibration = GazeCalibration.fit(self.samples)
            except (ValueError, np.linalg.LinAlgError) as error:
                self.window.destroy()
                self.finish(None, str(error))
            else:
                self.window.destroy()
                self.finish(calibration, f"校准完成 · 留一评估偏差 {calibration.error:.0%}")
            return
        self.hint = "看向新的圆点，然后按空格。"
        self.draw()

    def cancel(self):
        self.window.destroy()
        self.finish(None, "已取消校准")


class App:
    def __init__(self, root):
        self.root = root
        root.title("在席 VistaFocus 1.2")
        root.configure(bg=BG)
        self.normal_geometry = "1360x438+64+64"
        root.geometry(self.normal_geometry)
        root.minsize(1060, 398)
        root.protocol("WM_DELETE_WINDOW", self.close)
        root.bind("<F11>", lambda _event: self.toggle_display())
        root.bind("<Escape>", lambda _event: self.exit_fullscreen())
        self.worker = None
        self.stopping = False
        self.closing = None
        self.latest = None
        self.presence = PresenceTracker()
        self.returns = ReturnTracker()
        self.rest = RestTimer()
        self.actions = WindowsActions()
        self.displays = WindowsDisplays()
        self.pinned_display = None
        self.wide_toolbar = None
        self.next_session_query = 0.0
        self.last_session_query = None
        self.last_return_stamp = ""
        self.wake_until = 0.0
        self.locked_since = 0.0
        self.confirmed_absent = False
        self.lock_sent = False
        self.cal_window = None
        self.calibration = None
        self.position = None
        self.curtain = None
        self.curtain_dismissed = False
        self.rest_notice = None
        self.alert_open = None
        self.alert_sent = False
        self.shown_scan = None
        self.shown_preview = None
        self.camera_index = tk.StringVar(value="0")
        self.backend = tk.StringVar(value="DirectShow")
        self.delay = tk.StringVar(value="20")
        self.show_preview = tk.BooleanVar(value=True)
        self.enable_lock = tk.BooleanVar(value=False)
        self.enable_awake = tk.BooleanVar(value=False)
        self.enable_return = tk.BooleanVar(value=True)
        self.enable_alert = tk.BooleanVar(value=False)
        self.enable_curtain = tk.BooleanVar(value=False)
        self.enable_rest = tk.BooleanVar(value=False)
        self.build()
        root.after(0, self.poll)

    def build(self):
        style_controls(self.root)
        base = tk.Frame(self.root, bg=BG, padx=29, pady=18)
        base.pack(fill="both", expand=True)
        base.columnconfigure(0, weight=1)
        base.rowconfigure(1, weight=1)
        base.bind("<Configure>", self.resize_toolbar)

        head = tk.Frame(base, bg=BG)
        head.grid(row=0, column=0, sticky="ew")
        mark = brand_mark(head)
        mark.pack(side="left", padx=(0, 12))
        self.root.iconphoto(True, mark.photo)
        label(head, "在席", bg=BG, size=27, bold=True).pack(side="left")
        label(head, "VistaFocus", bg=BG, color=MUTED, size=16).pack(side="left", padx=10, pady=(4, 0))
        button(head, "关闭", self.close).pack(side="right")
        self.start_button = button(head, "启动检测", self.toggle, primary=True)
        self.start_button.pack(side="right", padx=(12, 8))
        self.display_button = button(head, "副屏全屏", self.toggle_display)
        self.display_button.pack(side="right")
        self.display_info = label(head, "", bg=BG, color=MUTED, size=13)
        self.display_info.pack(side="right", padx=16)

        area = tk.Frame(base, bg=BG)
        area.grid(row=1, column=0, sticky="nsew", pady=(15, 12))
        area.columnconfigure(0, weight=54, uniform="cards")
        area.columnconfigure(1, weight=26, uniform="cards")
        area.columnconfigure(2, weight=20, uniform="cards")
        area.rowconfigure(0, weight=1)
        self.presence_card = PresenceCard(area)
        self.presence_card.grid(row=0, column=0, sticky="nsew", padx=(0, 15))

        gaze_card = Card(area)
        gaze_card.grid(row=0, column=1, sticky="nsew", padx=(0, 15))
        gaze_header = tk.Frame(gaze_card.content, bg=CARD)
        gaze_header.pack(fill="x")
        label(gaze_header, "视线估计", bold=True, size=18).pack(side="left")
        self.cal_button = button(gaze_header, "九点校准", self.calibrate)
        self.cal_button.pack(side="right")
        self.gaze_info = label(gaze_card.content, "启动检测后可开始校准", color=MUTED, size=13)
        self.gaze_info.pack(side="bottom", fill="x", pady=(7, 0))
        self.map = GazeMap(gaze_card.content)
        self.map.pack(fill="both", expand=True, pady=(9, 0))

        camera_card = Card(area)
        camera_card.grid(row=0, column=2, sticky="nsew")
        label(camera_card.content, "摄像头预览", bold=True, size=18).pack(fill="x", pady=(4, 0))
        self.video_info = label(camera_card.content, "等待启动", color=MUTED, size=13)
        self.video_info.pack(side="bottom", fill="x", pady=(4, 0))
        self.preview = CameraThumbnail(camera_card.content)
        self.preview.pack(expand=True, pady=8)
        camera_card.content.bind("<Configure>", lambda event: self.video_info.configure(
            wraplength=max(100, event.width)))

        self.toolbar = Card(base, height=70, inset=13)
        self.toolbar.grid(row=2, column=0, sticky="ew")
        self.build_controls(self.toolbar.content)
        self.footer = label(base, FOOTER_TEXT, bg=BG, color=MUTED, size=13, wraplength=990)
        self.footer.grid(row=3, column=0, sticky="ew", pady=(8, 0))
        self.set_controls(False)

    def build_controls(self, parent):
        source = tk.Frame(parent, bg=CARD)
        source.grid(row=0, column=0, rowspan=2, sticky="w", padx=(0, 17))
        label(source, "摄像头", color=MUTED, bold=True, size=13).pack(side="left", padx=(0, 7))
        self.index_box = self.combo(source, 3, self.camera_index, tuple(range(10)))
        self.index_box.pack(side="left", padx=(0, 6))
        self.backend_box = self.combo(source, 17, self.backend, tuple(CAMERA_APIS))
        self.backend_box.pack(side="left")
        self.check(source, "显示预览", self.show_preview).pack(side="left", padx=(6, 0))

        self.power_options = tk.Frame(parent, bg=CARD)
        self.power_options.grid(row=0, column=1, sticky="w")
        self.check(self.power_options, "离席锁屏", self.enable_lock).pack(side="left")
        self.delay_box = self.combo(self.power_options, 3, self.delay, ("10", "20", "30", "60"))
        self.delay_box.pack(side="left", padx=(3, 4))
        label(self.power_options, "秒", color=MUTED, size=13).pack(side="left")
        self.check(self.power_options, "在席保持唤醒", self.enable_awake).pack(side="left", padx=(12, 0))
        self.check(self.power_options, "锁屏回席亮屏", self.enable_return).pack(side="left", padx=(8, 0))

        self.extras = tk.Frame(parent, bg=CARD)
        self.extras.grid(row=1, column=1, sticky="w")
        self.check(self.extras, "多人提醒", self.enable_alert).pack(side="left")
        self.check(self.extras, "多人时遮挡主屏", self.enable_curtain).pack(side="left", padx=(8, 0))
        self.check(self.extras, "20 分钟休息提醒", self.enable_rest).pack(side="left", padx=(8, 0))
        parent.columnconfigure(1, weight=1)
        parent.rowconfigure(0, weight=1)
        parent.rowconfigure(1, weight=1)

    def resize_toolbar(self, event):
        wide = event.width >= 1430
        if wide == self.wide_toolbar:
            return
        self.wide_toolbar = wide
        self.toolbar.configure(height=57 if wide else 79)
        self.extras.grid_configure(row=0 if wide else 1, column=2 if wide else 1,
                                   rowspan=2 if wide else 1, sticky="e" if wide else "w")
        self.power_options.grid_configure(rowspan=2 if wide else 1, sticky="" if wide else "w")

    def combo(self, parent, width, variable, values):
        return ttk.Combobox(parent, width=width, textvariable=variable, values=values,
                            style="VF.TCombobox", font=typeface(13), state="readonly")

    def check(self, parent, title, variable):
        return tk.Checkbutton(parent, text=title, variable=variable, bg=CARD,
                              fg=TEXT, activebackground=CARD, activeforeground=ACCENT,
                              selectcolor=INSET, font=typeface(13), highlightthickness=1,
                              highlightbackground=CARD, highlightcolor=ACCENT,
                              padx=1, pady=0)

    def show(self):
        target = self.displays.wide_secondary()
        if target is None:
            self.root.deiconify()
        else:
            self.fit_display(target)

    def fit_display(self, target):
        if self.root.state() == "normal":
            self.normal_geometry = self.root.geometry()
        self.pinned_display = target
        self.root.withdraw()
        self.root.overrideredirect(True)
        self.root.attributes("-topmost", True)
        self.root.geometry(f"{target.width}x{target.height}")
        self.root.deiconify()
        self.root.update_idletasks()
        if not self.displays.place(self.root, target):
            self.exit_fullscreen()
            self.footer.configure(text="无法贴合副屏，请检查显示器连接")
            return
        self.display_info.configure(text=f"副屏  {target.width} × {target.height}")
        self.display_button.configure(text="窗口模式")

    def exit_fullscreen(self):
        if self.pinned_display is None:
            return
        self.pinned_display = None
        self.root.withdraw()
        self.root.overrideredirect(False)
        self.root.attributes("-topmost", False)
        self.root.geometry(self.normal_geometry)
        self.root.deiconify()
        self.display_info.configure(text="")
        self.display_button.configure(text="副屏全屏")

    def toggle_display(self):
        if self.pinned_display is not None:
            self.exit_fullscreen()
            return
        target = self.displays.wide_secondary()
        if target is None:
            self.footer.configure(text="未找到 1920 × 480 的副屏")
            return
        self.fit_display(target)
        self.footer.configure(text=FOOTER_TEXT)

    def set_controls(self, running):
        self.start_button.configure(text="停止检测" if running else "启动检测", state="normal")
        self.index_box.configure(state="disabled" if running else "readonly")
        self.backend_box.configure(state="disabled" if running else "readonly")
        self.cal_button.configure(state="disabled")

    def toggle(self):
        if self.worker:
            if self.cal_window:
                self.cal_window.cancel()
            self.stopping = True
            self.worker.stop.set()
            self.start_button.configure(text="正在停止…", state="disabled")
            self.cal_button.configure(state="disabled")
            self.actions.power()
            self.clear_notifications()
            return
        self.worker = CameraWorker(int(self.camera_index.get()), self.backend.get())
        self.stopping = False
        self.latest = None
        self.calibration = None
        self.position = None
        self.presence = PresenceTracker()
        self.returns = ReturnTracker()
        self.rest = RestTimer()
        self.confirmed_absent = False
        self.next_session_query = 0.0
        self.last_session_query = None
        self.last_return_stamp = ""
        self.wake_until = 0.0
        self.shown_scan = None
        self.shown_preview = None
        self.curtain_dismissed = False
        self.presence_card.set_return("锁屏回席 · 暂无记录")
        self.presence_card.set_status("starting", "正在加载检测模型")
        self.lock_sent = False
        self.footer.configure(text=FOOTER_TEXT)
        self.set_controls(True)

    def calibrate(self):
        self.cal_window = CalibrationWindow(self.root, self.calibration_finished)
        self.cal_button.configure(state="disabled")
        self.position = None
        self.draw_map()

    def calibration_finished(self, calibration, message):
        self.cal_window = None
        if calibration is not None:
            self.calibration = calibration
        self.footer.configure(text=message)

    def draw_map(self):
        self.map.position = self.position
        self.map.render()

    def show_image(self, rgb, fallback):
        enabled = self.show_preview.get()
        self.preview.show(rgb if enabled else None, fallback if enabled else "预览已隐藏")

    def poll(self):
        now = monotonic()
        if self.closing is not None:
            if self.worker is None or not self.worker.thread.is_alive() or now >= self.closing:
                self.root.destroy()
                return
        elif self.worker:
            if not self.worker.thread.is_alive():
                detail = self.worker.failure
                self.worker = None
                self.set_controls(False)
                self.display_idle(detail)
            elif self.stopping:
                self.display_idle(stopping=True)
            else:
                self.update_session(now)
                if self.returns.locked and not self.enable_return.get():
                    self.worker.pause.set()
                else:
                    self.worker.pause.clear()
                scan = self.worker.latest
                if scan is not None and scan is not self.latest:
                    self.latest = scan
                    self.display_scan(scan, now)
                self.update_sampling_view(now)
                self.update_power(now)
                self.update_privacy(now)
        self.root.after(150, self.poll)

    def display_idle(self, detail="", stopping=False):
        self.actions.power()
        self.clear_notifications()
        if self.cal_window:
            self.cal_window.cancel()
        self.position = None
        self.draw_map()
        self.presence_card.set_status("stopping" if stopping else "idle", "检测已暂停")
        self.gaze_info.configure(text="启动检测后可开始校准")
        message = "正在释放摄像头…" if stopping else "摄像头已停止"
        self.video_info.configure(text=message)
        self.show_image(None, message)
        if detail:
            self.footer.configure(text=detail)

    def update_session(self, now):
        if now < self.next_session_query:
            return
        self.next_session_query = now + 0.60
        locked = self.actions.session_locked()
        if locked is None:
            if self.last_session_query is None:
                self.presence_card.set_return("锁屏回席 · 无法读取 Windows 会话状态")
            return
        self.last_session_query = now
        if locked is self.returns.locked:
            return
        fresh_absence = (self.confirmed_absent and self.latest is not None
                         and now - self.latest.started <= MAX_SCAN_GAP)
        self.returns.set_locked(locked, fresh_absence)
        if locked:
            self.locked_since = now
            self.last_return_stamp = ""
            self.rest = RestTimer()
            self.clear_notifications()
            if self.cal_window:
                self.cal_window.cancel()
            self.presence_card.set_return("锁屏回席 · 等待有效采样")
        else:
            self.wake_until = 0.0
            self.lock_sent = True

    def update_sampling_view(self, now):
        scan = self.latest
        fresh = scan is not None and now - scan.started <= MAX_SCAN_GAP
        preview_enabled = self.show_preview.get()
        displayed = scan if fresh and preview_enabled else None
        if displayed is not self.shown_scan or preview_enabled != self.shown_preview:
            self.shown_scan = displayed
            self.shown_preview = preview_enabled
            self.show_image(displayed.rgb if displayed else None,
                            "预览已隐藏" if not preview_enabled else "等待采样画面")
        phase = self.worker.phase
        if self.worker.pause.is_set() and phase == "idle":
            status = "摄像头已关闭 · 锁屏回席检测已停用"
        elif phase == "capture":
            status = "摄像头开启 · 正在采样"
        elif phase == "inference":
            status = "摄像头已关闭 · 正在分析"
        elif phase == "idle":
            remaining = ceil(max(0.0, self.worker.next_start - now))
            status = f"摄像头已关闭 · 约 {remaining} 秒后采样"
        else:
            status = "正在载入模型"
        if fresh and scan.valid_frames:
            status += f"  ·  上次 {scan.valid_frames} 帧"
        self.video_info.configure(text=status)
        if not fresh and scan is not None:
            self.presence_card.set_status("waiting", "上次检测结果已过期")
            if self.position is not None:
                self.update_gaze(None)
        self.cal_button.configure(state="normal" if not self.cal_window and not self.returns.locked
                                  and scan is not None else "disabled")

    def display_scan(self, scan, now):
        fresh = now - scan.started <= MAX_SCAN_GAP
        evidence = scan.evidence if fresh else None
        state = self.presence.update(evidence, scan.started, int(self.delay.get()))
        self.confirmed_absent = state.state == "absent"
        detail = (f"检测依据 · {scan.source}" if scan.source and fresh
                  else "视野内未检测到人体")
        if state.state == "leaving":
            detail = f"持续无人，至少再等 {state.remaining:.0f} 秒"
        elif evidence is None:
            detail = scan.detail or "等待有效采样"
        self.presence_card.set_status(state.state, detail)

        if self.returns.locked and scan.started >= self.locked_since:
            returned = self.returns.update(evidence)
            if self.enable_return.get() and returned:
                self.wake_until = now + 5.0
                self.last_return_stamp = datetime.now().strftime("%H:%M:%S")
                self.presence_card.set_return(
                    f"锁屏回席 · {self.last_return_stamp} 检测到有人", ACCENT)
            elif self.enable_return.get() and not self.last_return_stamp and evidence is None:
                self.presence_card.set_return("锁屏回席 · 本次采样无有效画面", GOLD)
            elif self.enable_return.get() and not self.last_return_stamp and evidence is False:
                self.presence_card.set_return("锁屏回席 · 等待返回")
        if evidence is True and self.returns.locked is False:
            self.lock_sent = False
        if (self.enable_lock.get() and state.can_lock and not self.lock_sent
                and self.returns.locked is False and not self.cal_window
                and self.actions.idle_seconds() >= 3.0):
            self.lock_sent = True
            self.footer.configure(text="已向 Windows 请求锁屏" if self.actions.lock()
                                  else "Windows 未接受锁屏请求")
        if self.rest.update(evidence if self.enable_rest.get() and self.returns.locked is False
                            else None, scan.started):
            self.show_rest_reminder()
        self.update_gaze(scan.gaze if fresh else None)
        if self.cal_window:
            self.cal_window.update(scan)

    def update_power(self, now):
        if self.returns.locked:
            enabled = self.enable_return.get()
            success = self.actions.power(system=enabled, display=enabled and now < self.wake_until)
            if not success:
                self.footer.configure(text="Windows 未接受电源请求")
            return
        scan = self.latest
        awake = (self.enable_awake.get() and scan is not None and scan.evidence is True
                 and now - scan.started <= MAX_SCAN_GAP)
        self.actions.power(system=awake, display=awake)

    def update_privacy(self, now):
        scan = self.latest
        multiple = (self.returns.locked is False and not self.cal_window and scan is not None
                    and now - scan.started <= MAX_SCAN_GAP and scan.faces >= 2)
        self.presence_card.set_privacy("检测到两张或更多人脸" if multiple and (
            self.enable_alert.get() or self.enable_curtain.get()) else "")
        if not multiple:
            self.curtain_dismissed = False
            self.alert_sent = False
        if not multiple or not self.enable_curtain.get():
            self.hide_curtain()
        elif not self.curtain and not self.curtain_dismissed:
            self.show_curtain()
        if not multiple or not self.enable_alert.get():
            self.dismiss_notice("alert_open")
        elif not self.alert_sent and not self.curtain:
            self.alert_sent = True
            self.show_notice("alert_open", "多人提醒", "最近一次采样检测到两张或更多人脸。")
        if not self.enable_rest.get():
            self.dismiss_notice("rest_notice")

    def show_curtain(self):
        self.curtain = tk.Toplevel(self.root, bg=BG)
        self.curtain.title("VistaFocus 隐私遮挡")
        self.curtain.geometry("+0+0")
        self.curtain.attributes("-fullscreen", True)
        self.curtain.attributes("-topmost", True)
        self.curtain.protocol("WM_DELETE_WINDOW", self.dismiss_curtain)
        self.curtain.bind("<Escape>", lambda event: self.dismiss_curtain())
        controls = tk.Frame(self.curtain, bg=BG)
        controls.place(relx=0.5, rely=0.5, anchor="center")
        label(controls, "检测到其他人脸，主屏已遮挡", bg=BG, size=18, bold=True).pack()
        button(controls, "恢复显示", self.dismiss_curtain, primary=True).pack(pady=18)
        self.curtain.focus_force()

    def dismiss_curtain(self):
        self.curtain_dismissed = True
        self.hide_curtain()

    def hide_curtain(self):
        if self.curtain:
            self.curtain.destroy()
            self.curtain = None

    def show_notice(self, field, title, message):
        self.dismiss_notice(field)
        notice = tk.Toplevel(self.root, bg=CARD, padx=16, pady=12)
        setattr(self, field, notice)
        notice.title(f"VistaFocus · {title}")
        notice.attributes("-topmost", True)
        notice.protocol("WM_DELETE_WINDOW", lambda: self.dismiss_notice(field))
        label(notice, title, size=14, bold=True).pack(fill="x")
        label(notice, message, color=MUTED).pack(fill="x", pady=8)
        button(notice, "知道了", lambda: self.dismiss_notice(field)).pack(anchor="e")
        notice.after(12_000, lambda: self.dismiss_notice(field))

    def show_rest_reminder(self):
        self.show_notice("rest_notice", "休息提醒", "已连续在席约 20 分钟。可以看向远处约 20 秒。")

    def dismiss_notice(self, field):
        notice = getattr(self, field)
        if notice:
            notice.destroy()
            setattr(self, field, None)

    def clear_notifications(self):
        self.hide_curtain()
        self.dismiss_notice("alert_open")
        self.dismiss_notice("rest_notice")
        self.presence_card.set_privacy("")

    def update_gaze(self, features):
        if self.cal_window:
            text = "正在校准"
        elif features is None:
            text = "等待清晰、可见的双眼"
        elif self.calibration is None:
            text = "双眼可用 · 请校准"
        else:
            self.position = self.calibration.predict(features)
            if np.any(self.position < 0) or np.any(self.position > 1):
                text = "估计值超出校准屏幕"
            else:
                text = f"水平 {self.position[0]:.0%}  ·  垂直 {self.position[1]:.0%}"
            self.gaze_info.configure(text=text)
            self.draw_map()
            return
        self.position = None
        self.gaze_info.configure(text=text)
        self.draw_map()

    def close(self):
        self.actions.power()
        self.clear_notifications()
        if self.worker:
            self.worker.stop.set()
        self.closing = monotonic() + 1.5


def main():
    enable_per_monitor_dpi()
    root = tk.Tk()
    root.withdraw()
    app = App(root)
    app.show()
    root.mainloop()
    return 0


if __name__ == "__main__":
    freeze_support()
    raise SystemExit(main())
