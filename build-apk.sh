#!/bin/sh
# Butuh JDK, aapt, dalvik-exchange, zipalign, apksigner, android.jar (API 23).
set -e
cd "$(dirname "$0")"
JAR=${ANDROID_JAR:-/usr/lib/android-sdk/platforms/android-23/android.jar}
rm -rf out; mkdir out
javac --release 8 -cp "$JAR" -d out src/com/mirrorhp/desk/*.java
dalvik-exchange --dex --output=classes.dex out
aapt package -f -M AndroidManifest.xml -I "$JAR" -F raw.apk
aapt add raw.apk classes.dex
zipalign -f 4 raw.apk aligned.apk
apksigner sign --ks key.jks --ks-pass pass:mirrorhp --out ../desk.apk aligned.apk
rm -rf out classes.dex raw.apk aligned.apk
