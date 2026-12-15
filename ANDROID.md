# FrameForge on Android

Status: **first port, untested on a device.** The desktop app is unchanged in behaviour; the
Android build shares all editing/encoding code and adds a phone UI.

## Building

CI: **Actions → android → Run workflow**, then download `frameforge-android` (an `.apk`).

Locally (needs the Android SDK + NDK and a JDK):

```sh
rustup target add aarch64-linux-android
cargo install cargo-apk --locked
export ANDROID_HOME=...        # SDK location
export ANDROID_NDK_ROOT=...    # NDK location
cargo apk run --release --lib  # builds, installs and starts it on a connected phone
```

Install the downloaded APK by copying it to the phone and allowing "install unknown apps".

## How it differs from desktop

- **Entry point:** `android_main` in `src/lib.rs` (NativeActivity, no Java code). Desktop starts from `src/main.rs`.
- **Renderer:** wgpu (Vulkan/GL) on Android, glow on desktop.
- **Files:** there are no native file dialogs, so `src/files.rs` has a small in-app browser
  (Pictures, Download, DCIM, Documents, and the app's own folder). Photos/media access is requested at
  runtime via JNI (`src/android_perm.rs`). The *App folder* shortcut always works without permission
  (`Android/data/io.github.jhosuers.frameforge/files`).
- **Layout:** windows narrower than 720 points switch to a phone layout: preview + filmstrip, a quick
  action bar (Select / Delete / Duplicate / Save frame), and a full-screen *Tools* page behind the
  `☰ Tools` button. Tap *Select* to pick several frames by tapping.
- **Min Android:** 11 (API 30). Saving into Pictures/ works for image files on 11+; other folders may refuse.
- You can try the in-app browser on desktop with `cargo run --features inapp-files`.

## Known gaps / things to test first

1. Whether the build succeeds at all in CI (cargo-apk, NDK, libwebp via the NDK compiler).
2. The permission prompt (`requestPermissions` is called from the native thread).
3. Soft keyboard for text fields (file name, typing into number boxes). Sliders and the drag
   boxes are the touch-friendly path.
4. Long-press on a frame should open the context menu; the quick action bar is the fallback.
5. Memory: very large GIFs decode every frame to RGBA in RAM.
6. No pinch-to-zoom yet; use the zoom dropdown.
