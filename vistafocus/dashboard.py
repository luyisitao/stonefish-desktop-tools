import tkinter as tk
from tkinter import font as tkfont, ttk

from PIL import Image, ImageDraw, ImageOps, ImageTk


BG = "#FBF6F4"
CARD = "#FFFCFA"
INSET = "#F5EDF4"
TEXT = "#2D2134"
MUTED = "#766478"
ACCENT = "#9F386F"
GOLD = "#8A552E"
FONT = "Microsoft YaHei UI"
FOOTER_TEXT = "每 10 秒采样约 1 秒 · 本机处理 · 不保存视频"

STATES = {
    "idle": ("未启动", "#49374E", "#FBEAF0", "#EEE5FA", "#A95F95", "#7A60AA"),
    "starting": ("正在启动", "#49374E", "#FBEAF0", "#EEE5FA", "#A95F95", "#7A60AA"),
    "stopping": ("停止中", "#49374E", "#FBEAF0", "#EEE5FA", "#A95F95", "#7A60AA"),
    "waiting": ("等待新采样", "#49374E", "#FBEAF0", "#EEE5FA", "#A95F95", "#7A60AA"),
    "unknown": ("状态未知", "#49374E", "#FBEAF0", "#EEE5FA", "#A95F95", "#7A60AA"),
    "present": ("有人在席", "#284E40", "#E4F3E8", "#F7ECEB", "#4E9D7E", "#5D7EB5"),
    "leaving": ("确认离席中", "#6B4224", "#FCEBD9", "#F9E7F0", "#CB785D", "#AB6085"),
    "absent": ("无人在席", "#82364F", "#FDE8EB", "#F2E5F8", "#D56688", "#9A63B2"),
}


def typeface(size, bold=False):
    return (FONT, -size, "bold" if bold else "normal")


def label(parent, text="", *, bg=CARD, color=TEXT, size=14, bold=False, **kwargs):
    return tk.Label(parent, text=text, bg=bg, fg=color, font=typeface(size, bold),
                    anchor="w", justify="left", padx=0, pady=0, **kwargs)


def button(parent, text, command, primary=False):
    bg, fg = ("#763A65", "#FFFFFF") if primary else ("#F1E8EF", TEXT)
    return tk.Button(parent, text=text, command=command, bg=bg, fg=fg,
                     activebackground="#924F7E" if primary else "#E9DAE7",
                     activeforeground=fg, disabledforeground="#827485",
                     font=typeface(14, True), relief="flat", bd=0,
                     highlightthickness=1, highlightbackground=parent.cget("background"),
                     highlightcolor="#98588B", padx=13, pady=6)


def style_controls(root):
    style = ttk.Style(root)
    style.theme_use("clam")
    style.configure("VF.TCombobox", font=typeface(13), padding=(6, 4),
                    bordercolor="#E9DDE6", lightcolor="#F6EEF5", darkcolor="#F6EEF5",
                    background="#F6EEF5", arrowcolor="#624858", foreground=TEXT)
    style.map("VF.TCombobox",
              fieldbackground=[("disabled", "#F5F0F2"), ("readonly", "#F8F1F6")],
              foreground=[("disabled", MUTED), ("readonly", TEXT)],
              selectbackground=[("readonly", "#F8F1F6")], selectforeground=[("readonly", TEXT)])
    root.option_add("*TCombobox*Listbox.font", typeface(14))
    root.option_add("*TCombobox*Listbox.background", CARD)
    root.option_add("*TCombobox*Listbox.foreground", TEXT)


def rounded_mask(size, radius):
    width, height = size
    mask = Image.new("L", (width * 2, height * 2))
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, width * 2 - 1, height * 2 - 1),
                                           radius=radius * 2, fill=255)
    return mask.resize(size, Image.Resampling.LANCZOS)


def gradient_surface(size, radius, start, end):
    ramp = Image.linear_gradient("L").transpose(Image.Transpose.ROTATE_90)
    image = ImageOps.colorize(ramp.resize(size, Image.Resampling.BILINEAR), start, end)
    image.putalpha(rounded_mask(size, radius))
    return image


def brand_mark(parent):
    mark = tk.Canvas(parent, width=46, height=46, bg=BG, highlightthickness=0)
    mark.photo = ImageTk.PhotoImage(
        gradient_surface((46, 46), 15, "#C45583", "#8163AE"), master=mark)
    mark.create_image(0, 0, anchor="nw", image=mark.photo)
    for x, y, dx, dy in ((12, 12, 1, 1), (34, 12, -1, 1),
                         (12, 34, 1, -1), (34, 34, -1, -1)):
        mark.create_line(x, y + dy * 6, x, y, x + dx * 6, y,
                         fill="#FFF3F9", width=2, capstyle="round", joinstyle="round")
    mark.create_oval(19, 19, 27, 27, fill="#FFFFFF", outline="")
    return mark


class Card(tk.Canvas):
    def __init__(self, parent, *, inset=19, height=166):
        super().__init__(parent, bg=BG, highlightthickness=0, height=height, width=1)
        self.inset = inset
        self.surface = self.create_image(0, 0, anchor="nw")
        self.content = tk.Frame(self, bg=CARD)
        self.content_window = self.create_window(inset, inset, anchor="nw", window=self.content)
        self.bind("<Configure>", self.layout)

    def layout(self, event):
        size = (event.width, event.height)
        self.photo = ImageTk.PhotoImage(gradient_surface(size, 22, CARD, CARD), master=self)
        self.itemconfigure(self.surface, image=self.photo)
        self.itemconfigure(self.content_window, width=max(1, event.width - self.inset * 2),
                           height=max(1, event.height - self.inset * 2))


class PresenceCard(tk.Canvas):
    def __init__(self, parent):
        super().__init__(parent, bg=BG, highlightthickness=0, height=205, width=1)
        self.state = "idle"
        self.detail = "启动检测后显示在席状态"
        self.return_text = "锁屏回席 · 暂无记录"
        self.return_color = MUTED
        self.privacy_text = ""
        self.surface_key = None
        self.orb_key = None
        self.pending_draw = None
        self.bind("<Configure>", lambda _event: self.queue_draw())

    def set_status(self, state, detail):
        if (state, detail) != (self.state, self.detail):
            self.state, self.detail = state, detail
            self.queue_draw()

    def set_return(self, text, color=MUTED):
        if (text, color) != (self.return_text, self.return_color):
            self.return_text, self.return_color = text, color
            self.queue_draw()

    def set_privacy(self, text):
        if text != self.privacy_text:
            self.privacy_text = text
            self.queue_draw()

    def queue_draw(self):
        if self.pending_draw is None:
            self.pending_draw = self.after_idle(self.render)

    def render(self):
        self.pending_draw = None
        w, h = self.winfo_width(), self.winfo_height()
        if w < 30 or h < 30:
            return
        name, ink, near, far, warm, cool = STATES[self.state]
        self.delete("all")
        surface_key = (w, h, near, far)
        if self.surface_key != surface_key:
            self.surface = ImageTk.PhotoImage(gradient_surface((w, h), 27, near, far), master=self)
            self.surface_key = surface_key
        self.create_image(0, 0, anchor="nw", image=self.surface)

        compact = h < 220
        left = min(40, max(21, w // 23))
        top = 27 if compact else 34
        self.create_oval(left, top - 4, left + 9, top + 5, fill=warm, outline="")
        self.create_text(left + 20, top, text="在席状态", anchor="w",
                         font=typeface(16, True), fill=ink)
        orb_size = min(158, round(h * (0.43 if compact else 0.56)), round(w * 0.235))
        orb_x = w - left - orb_size // 2 - 10
        orb_y = round(h * (0.46 if compact else 0.50))
        self.draw_orb(orb_x, orb_y, orb_size, warm, cool)

        available = orb_x - orb_size / 2 - left - 26
        font = tkfont.Font(font=typeface(min(86, int(h * (0.29 if compact else 0.32))), True),
                           root=self)
        while font.measure(name) > available and abs(font.cget("size")) > 23:
            font.configure(size=font.cget("size") + 2)
        self.heading_font = font
        self.create_text(left, round(h * 0.43), text=name, anchor="w", font=font, fill=ink)

        self.create_text(left + 2, round(h * 0.68), text=self.detail, anchor="w",
                         font=typeface(14 if compact else 17), fill=ink,
                         width=max(100, int(available) + 4))
        divider = h - (36 if compact else 54)
        self.create_line(left, divider, w - left, divider, fill="#FFFFFF", width=1)
        self.create_text(left + 2, (h + divider) / 2, text=self.return_text, anchor="w",
                         font=typeface(14), fill=self.return_color, width=w - left * 2)
        if self.privacy_text:
            self.create_text(w - left, top, text=self.privacy_text, anchor="e",
                             font=typeface(14, True), fill=GOLD)

    def draw_orb(self, x, y, size, warm, cool):
        outer, middle, inner = size / 2 + 13, size / 2 + 4, size / 2 - 9
        for radius, stroke in ((outer, "#FFFFFF"), (middle, "#FFFFFF")):
            self.create_oval(x - radius, y - radius, x + radius, y + radius,
                             outline=stroke, width=1)
        diameter = max(1, round(inner * 2))
        orb_key = (diameter, warm, cool)
        if self.orb_key != orb_key:
            self.orb = ImageTk.PhotoImage(gradient_surface((diameter, diameter), diameter, warm, cool),
                                          master=self)
            self.orb_key = orb_key
        self.create_image(x, y, image=self.orb)
        d = diameter * 0.17
        if self.state == "present":
            self.create_line(x - d, y, x - d * 0.25, y + d * 0.65, x + d, y - d * 0.75,
                             fill="#FFFFFF", width=5, capstyle="round", joinstyle="round")
        elif self.state in ("absent", "leaving"):
            self.create_line(x - d, y, x + d, y, fill="#FFFFFF", width=5, capstyle="round")
        else:
            self.create_oval(x - d, y - d, x + d, y + d, outline="#FFFFFF", width=3)
            dot = d * 0.28
            self.create_oval(x - dot, y - dot, x + dot, y + dot, fill="#FFFFFF", outline="")


class CameraThumbnail(tk.Canvas):
    def __init__(self, parent):
        super().__init__(parent, bg=CARD, highlightthickness=0, width=212, height=120)
        self.rgb = None
        self.caption = "摄像头未启动"
        self.bind("<Configure>", lambda _event: self.render())

    def show(self, rgb, caption):
        if rgb is self.rgb and caption == self.caption:
            return
        self.rgb, self.caption = rgb, caption
        self.render()

    def render(self):
        w, h = self.winfo_width(), self.winfo_height()
        if w < 10 or h < 10:
            return
        self.delete("all")
        fills = ("#F6ECEF", "#EDE5F6")
        frame = gradient_surface((w, h), 15, *fills)
        if self.rgb is not None:
            image = ImageOps.mirror(Image.fromarray(self.rgb))
            image.thumbnail((w, h), Image.Resampling.LANCZOS)
            frame.paste(image, ((w - image.width) // 2, (h - image.height) // 2))
            frame.putalpha(rounded_mask((w, h), 15))
        self.photo = ImageTk.PhotoImage(frame, master=self)
        self.create_image(0, 0, image=self.photo, anchor="nw")
        if self.rgb is None:
            if h < 62:
                self.create_text(w / 2, h / 2, text=self.caption, font=typeface(13), fill=MUTED)
                return
            x, y = w / 2, h / 2 - 13
            self.create_rectangle(x - 12, y - 7, x + 12, y + 8, outline="#9F789B", width=2)
            self.create_line(x - 7, y - 7, x - 3, y - 11, x + 3, y - 11, x + 7, y - 7,
                             fill="#9F789B", width=2, joinstyle="round")
            self.create_oval(x - 4, y - 4, x + 4, y + 4, outline="#9F789B", width=2)
            self.create_text(x, y + 29, text=self.caption, font=typeface(13), fill=MUTED)


class GazeMap(tk.Canvas):
    def __init__(self, parent):
        super().__init__(parent, bg=CARD, highlightthickness=0, height=92, width=1)
        self.position = None
        self.bind("<Configure>", lambda _event: self.render())

    def render(self):
        w, h = self.winfo_width(), self.winfo_height()
        self.delete("all")
        width = min(w - 12, (h - 14) * 1.95)
        if width < 45:
            return
        height = width / 1.95
        x, y = (w - width) / 2, max(2, (h - height) / 2 - 4)
        self.create_rectangle(x, y, x + width, y + height, fill="#F6EEF6", outline="#E4D4E3")
        for fraction in (1/3, 2/3):
            self.create_line(x + fraction * width, y, x + fraction * width, y + height,
                             fill="#E4D4E3", dash=(3, 4))
            self.create_line(x, y + fraction * height, x + width, y + fraction * height,
                             fill="#E4D4E3", dash=(3, 4))
        self.create_line(w / 2 - 13, y + height + 7, w / 2 + 13, y + height + 7,
                         fill="#D7BFD6", width=2, capstyle="round")
        if self.position is not None:
            px, py = (min(1.0, max(0.0, value)) for value in self.position)
            cx, cy = x + px * width, y + py * height
            self.create_oval(cx - 9, cy - 9, cx + 9, cy + 9, outline=ACCENT, width=2)
            self.create_oval(cx - 3, cy - 3, cx + 3, cy + 3, fill=ACCENT, outline="")
