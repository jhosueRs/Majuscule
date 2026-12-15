//! File selection. Desktop uses native dialogs (rfd). Android has no such thing for plain
//! Rust apps, so there we use a simple in-app browser over shared storage.

use eframe::egui;
use std::path::{Path, PathBuf};
use std::sync::OnceLock;

/// True when the in-app browser is used instead of native dialogs.
/// (Enable with `--features inapp-files` to try the browser on desktop.)
pub const USE_BROWSER: bool = cfg!(any(target_os = "android", feature = "inapp-files"));

static APP_DIR: OnceLock<PathBuf> = OnceLock::new();

/// The app's own external folder (needs no permission). Set once on Android start-up.
#[cfg_attr(not(target_os = "android"), allow(dead_code))]
pub fn set_app_dir(p: PathBuf) {
    let _ = APP_DIR.set(p);
}

pub fn app_dir() -> Option<&'static PathBuf> {
    APP_DIR.get()
}

pub fn default_dir() -> PathBuf {
    if cfg!(target_os = "android") {
        let pictures = PathBuf::from("/storage/emulated/0/Pictures");
        if pictures.is_dir() {
            return pictures;
        }
        if let Some(a) = app_dir() {
            return a.clone();
        }
        return PathBuf::from("/storage/emulated/0");
    }
    std::env::var_os("HOME")
        .or_else(|| std::env::var_os("USERPROFILE"))
        .map(PathBuf::from)
        .unwrap_or_else(|| PathBuf::from("."))
}

fn shortcuts() -> Vec<(String, PathBuf)> {
    let mut v = vec![];
    if cfg!(target_os = "android") {
        let base = PathBuf::from("/storage/emulated/0");
        for (label, sub) in [
            ("Pictures", "Pictures"),
            ("Download", "Download"),
            ("DCIM", "DCIM"),
            ("Documents", "Documents"),
            ("Storage", ""),
        ] {
            v.push((label.to_string(), base.join(sub)));
        }
    } else {
        let home = default_dir();
        v.push(("Home".to_string(), home.clone()));
        for sub in ["Pictures", "Downloads", "Desktop"] {
            let p = home.join(sub);
            if p.is_dir() {
                v.push((sub.to_string(), p));
            }
        }
    }
    if let Some(a) = app_dir() {
        v.push(("App folder".to_string(), a.clone()));
    }
    v
}

fn storage_permission_ok() -> bool {
    #[cfg(target_os = "android")]
    {
        crate::android_perm::has_storage_permission()
    }
    #[cfg(not(target_os = "android"))]
    {
        true
    }
}

fn request_storage_permission() {
    #[cfg(target_os = "android")]
    crate::android_perm::request_storage_permission();
}

// ---------------------------------------------------------------------------
// Native dialogs (desktop)
// ---------------------------------------------------------------------------

#[cfg(not(target_os = "android"))]
pub mod native {
    use std::path::{Path, PathBuf};

    pub fn open() -> Option<PathBuf> {
        rfd::FileDialog::new()
            .add_filter("Animated images", &["gif", "png", "apng", "webp"])
            .add_filter("All files", &["*"])
            .pick_file()
    }

    /// `filters` are tried in order; the first is the default.
    pub fn save(filters: &[(&str, &[&str])], file_name: String, dir: Option<&Path>) -> Option<PathBuf> {
        let mut dlg = rfd::FileDialog::new();
        for (name, exts) in filters {
            dlg = dlg.add_filter(*name, exts);
        }
        dlg = dlg.set_file_name(file_name);
        if let Some(d) = dir {
            dlg = dlg.set_directory(d);
        }
        dlg.save_file()
    }

    pub fn pick_folder() -> Option<PathBuf> {
        rfd::FileDialog::new()
            .set_title("Choose a folder for the PNG files")
            .pick_folder()
    }
}

#[cfg(target_os = "android")]
pub mod native {
    use std::path::{Path, PathBuf};
    pub fn open() -> Option<PathBuf> {
        None
    }
    pub fn save(_: &[(&str, &[&str])], _: String, _: Option<&Path>) -> Option<PathBuf> {
        None
    }
    pub fn pick_folder() -> Option<PathBuf> {
        None
    }
}

// ---------------------------------------------------------------------------
// In-app browser
// ---------------------------------------------------------------------------

#[derive(Clone, Debug, PartialEq)]
pub enum Purpose {
    OpenAnimation,
    SaveAnimation,
    SaveFrame(usize),
    ExportSequence(Vec<usize>),
}

pub enum Outcome {
    /// A file to open, a full path to save to, or a folder (for sequences).
    Picked(PathBuf),
    Cancelled,
}

struct Entry {
    name: String,
    is_dir: bool,
    size: u64,
}

pub struct Browser {
    pub purpose: Purpose,
    dir: PathBuf,
    name: String,
    entries: Vec<Entry>,
    loaded_dir: Option<PathBuf>,
    error: Option<String>,
    perm_ok: bool,
    last_perm_check: f64,
}

fn is_image(name: &str) -> bool {
    matches!(
        Path::new(name)
            .extension()
            .and_then(|e| e.to_str())
            .map(|e| e.to_ascii_lowercase())
            .as_deref(),
        Some("gif" | "png" | "apng" | "webp" | "jpg" | "jpeg")
    )
}

fn size_text(b: u64) -> String {
    if b >= 1 << 20 {
        format!("{:.1} MB", b as f64 / (1 << 20) as f64)
    } else if b >= 1 << 10 {
        format!("{:.0} KB", b as f64 / (1 << 10) as f64)
    } else {
        format!("{b} B")
    }
}

impl Browser {
    pub fn new(purpose: Purpose, dir: PathBuf, name: String) -> Self {
        Self {
            purpose,
            dir,
            name,
            entries: vec![],
            loaded_dir: None,
            error: None,
            perm_ok: storage_permission_ok(),
            last_perm_check: 0.0,
        }
    }

    fn reload(&mut self) {
        self.entries.clear();
        self.error = None;
        match std::fs::read_dir(&self.dir) {
            Ok(rd) => {
                for e in rd.flatten() {
                    let name = e.file_name().to_string_lossy().to_string();
                    if name.starts_with('.') {
                        continue;
                    }
                    let md = e.metadata().ok();
                    let is_dir = e.path().is_dir();
                    if !is_dir && !is_image(&name) {
                        continue;
                    }
                    self.entries.push(Entry {
                        name,
                        is_dir,
                        size: md.map(|m| m.len()).unwrap_or(0),
                    });
                }
                self.entries.sort_by(|a, b| {
                    b.is_dir
                        .cmp(&a.is_dir)
                        .then_with(|| a.name.to_lowercase().cmp(&b.name.to_lowercase()))
                });
            }
            Err(e) => self.error = Some(format!("Can't read this folder: {e}")),
        }
        self.loaded_dir = Some(self.dir.clone());
    }

    fn title(&self) -> String {
        match &self.purpose {
            Purpose::OpenAnimation => "Open an animation".into(),
            Purpose::SaveAnimation => "Save animation".into(),
            Purpose::SaveFrame(i) => format!("Save frame {}", i + 1),
            Purpose::ExportSequence(v) => format!("Choose a folder for {} PNG file(s)", v.len()),
        }
    }

    /// Draws the browser over the whole window.
    pub fn show(&mut self, ctx: &egui::Context) -> Option<Outcome> {
        let mut outcome = None;
        if self.loaded_dir.as_ref() != Some(&self.dir) {
            self.reload();
        }

        let now = ctx.input(|i| i.time);
        if now - self.last_perm_check > 1.0 {
            let ok = storage_permission_ok();
            if ok != self.perm_ok {
                self.perm_ok = ok;
                self.loaded_dir = None;
            }
            self.last_perm_check = now;
        }
        ctx.request_repaint_after(std::time::Duration::from_secs(1));

        let saving = matches!(self.purpose, Purpose::SaveAnimation | Purpose::SaveFrame(_));
        let folder_pick = matches!(self.purpose, Purpose::ExportSequence(_));

        egui::TopBottomPanel::bottom("browser_footer").show(ctx, |ui| {
            ui.add_space(6.0);
            let mut valid_name = false;
            if saving {
                ui.label("File name");
                ui.add(egui::TextEdit::singleline(&mut self.name).desired_width(f32::INFINITY));
                let n = self.name.trim();
                valid_name = !n.is_empty() && !n.contains('/') && !n.contains('\\');
                if valid_name && self.dir.join(n).exists() {
                    ui.colored_label(egui::Color32::from_rgb(255, 190, 60), "A file with this name exists and will be replaced.");
                }
            }
            ui.horizontal(|ui| {
                if ui.add_sized([110.0, 40.0], egui::Button::new("Cancel")).clicked() {
                    outcome = Some(Outcome::Cancelled);
                }
                if saving
                    && ui
                        .add_enabled(valid_name, egui::Button::new("Save here").min_size(egui::vec2(140.0, 40.0)))
                        .clicked()
                {
                    outcome = Some(Outcome::Picked(self.dir.join(self.name.trim())));
                }
                if folder_pick && ui.add_sized([180.0, 40.0], egui::Button::new("Use this folder")).clicked() {
                    outcome = Some(Outcome::Picked(self.dir.clone()));
                }
            });
            ui.add_space(6.0);
        });

        egui::CentralPanel::default().show(ctx, |ui| {
            ui.heading(self.title());

            if !self.perm_ok {
                ui.group(|ui| {
                    ui.colored_label(
                        egui::Color32::from_rgb(255, 190, 60),
                        "FrameForge needs permission to read your photos and media to browse them. \\
                         The \"App folder\" below always works without it.",
                    );
                    if ui.button("Grant access").clicked() {
                        request_storage_permission();
                    }
                });
            }

            ui.horizontal_wrapped(|ui| {
                for (label, path) in shortcuts() {
                    if ui.add(egui::Button::new(label).min_size(egui::vec2(0.0, 32.0))).clicked() {
                        self.dir = path;
                    }
                }
            });
            ui.horizontal(|ui| {
                if ui.add(egui::Button::new("⬆ Up").min_size(egui::vec2(0.0, 32.0))).clicked() {
                    if let Some(p) = self.dir.parent() {
                        self.dir = p.to_path_buf();
                    }
                }
                ui.label(self.dir.display().to_string());
            });
            if let Some(e) = &self.error {
                ui.colored_label(egui::Color32::LIGHT_RED, e);
            }
            ui.separator();

            let mut nav: Option<PathBuf> = None;
            let mut fill: Option<String> = None;
            let mut pick: Option<PathBuf> = None;
            egui::ScrollArea::vertical().auto_shrink([false, false]).show(ui, |ui| {
                if self.entries.is_empty() && self.error.is_none() {
                    ui.weak("Nothing to show here (only folders and GIF/PNG/WebP/JPEG files are listed).");
                }
                for e in &self.entries {
                    let (rect, resp) =
                        ui.allocate_exact_size(egui::vec2(ui.available_width(), 46.0), egui::Sense::click());
                    if resp.hovered() || resp.is_pointer_button_down_on() {
                        ui.painter().rect_filled(rect, 4.0, egui::Color32::from_gray(48));
                    }
                    let label = if e.is_dir {
                        format!("📁  {}", e.name)
                    } else {
                        format!("🖼  {}   ·   {}", e.name, size_text(e.size))
                    };
                    ui.painter().text(
                        rect.left_center() + egui::vec2(10.0, 0.0),
                        egui::Align2::LEFT_CENTER,
                        label,
                        egui::FontId::proportional(16.0),
                        ui.visuals().text_color(),
                    );
                    if resp.clicked() {
                        if e.is_dir {
                            nav = Some(self.dir.join(&e.name));
                        } else if self.purpose == Purpose::OpenAnimation {
                            pick = Some(self.dir.join(&e.name));
                        } else if saving {
                            fill = Some(e.name.clone());
                        }
                    }
                }
            });
            if let Some(d) = nav {
                self.dir = d;
            }
            if let Some(n) = fill {
                self.name = n;
            }
            if let Some(p) = pick {
                outcome = Some(Outcome::Picked(p));
            }
        });
        outcome
    }
}
