//! Runtime storage permission on Android, via JNI on the current Activity.
//! Reading photos/media needs READ_MEDIA_IMAGES (Android 13+) or READ_EXTERNAL_STORAGE.

use jni::objects::{JObject, JValue};
use jni::{JNIEnv, JavaVM};

fn with_activity<R>(f: impl FnOnce(&mut JNIEnv, &JObject) -> jni::errors::Result<R>) -> Option<R> {
    let ctx = ndk_context::android_context();
    let vm = unsafe { JavaVM::from_raw(ctx.vm().cast()) }.ok()?;
    let mut env = vm.attach_current_thread().ok()?;
    let activity = unsafe { JObject::from_raw(ctx.context().cast()) };
    f(&mut env, &activity).ok()
}

fn sdk_int(env: &mut JNIEnv) -> jni::errors::Result<i32> {
    env.get_static_field("android/os/Build$VERSION", "SDK_INT", "I")?.i()
}

fn needed(sdk: i32) -> &'static str {
    if sdk >= 33 {
        "android.permission.READ_MEDIA_IMAGES"
    } else {
        "android.permission.READ_EXTERNAL_STORAGE"
    }
}

pub fn has_storage_permission() -> bool {
    with_activity(|env, act| {
        let perm = needed(sdk_int(env)?);
        let s = env.new_string(perm)?;
        let r = env
            .call_method(act, "checkSelfPermission", "(Ljava/lang/String;)I", &[JValue::Object(&s)])?
            .i()?;
        Ok(r == 0) // PackageManager.PERMISSION_GRANTED
    })
    .unwrap_or(false)
}

pub fn request_storage_permission() {
    let _ = with_activity(|env, act| {
        let perm = needed(sdk_int(env)?);
        let string_class = env.find_class("java/lang/String")?;
        let arr = env.new_object_array(1, &string_class, JObject::null())?;
        let s = env.new_string(perm)?;
        env.set_object_array_element(&arr, 0, s)?;
        env.call_method(
            act,
            "requestPermissions",
            "([Ljava/lang/String;I)V",
            &[JValue::Object(&arr), JValue::Int(1)],
        )?;
        Ok(())
    });
}
