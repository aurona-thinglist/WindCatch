import glob
import os
import shutil
import sys
import zipfile


def main():
    if len(sys.argv) != 5:
        raise SystemExit("usage: add_apk_files.py <base.apk> <dex_dir> <libs_dir> <out.apk>")
    base_apk, dex_dir, libs_dir, out_apk = sys.argv[1:5]
    shutil.copyfile(base_apk, out_apk)
    with zipfile.ZipFile(out_apk, "a", compression=zipfile.ZIP_DEFLATED) as apk:
        dex_files = sorted(glob.glob(os.path.join(dex_dir, "classes*.dex")))
        if not dex_files:
            raise SystemExit("no dex files found: " + dex_dir)
        for dex in dex_files:
            apk.write(dex, os.path.basename(dex))
        native_dir = os.path.join(libs_dir, "arm64-v8a")
        native_files = sorted(glob.glob(os.path.join(native_dir, "*.so")))
        if not native_files:
            raise SystemExit("no native libraries found: " + native_dir)
        for native in native_files:
            apk.write(native, "lib/arm64-v8a/" + os.path.basename(native))


if __name__ == "__main__":
    main()
