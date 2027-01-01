package com.mirrorhp.desk;

import android.content.BroadcastReceiver;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.pm.ResolveInfo;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.drawable.Drawable;
import java.io.File;
import java.io.FileOutputStream;

/** Menyimpan ikon semua app sebagai PNG supaya bisa diambil laptop. Cuma bisa dipanggil lewat adb. */
public class Icons extends BroadcastReceiver {
    @Override public void onReceive(Context context, Intent intent) {
        PackageManager pm = context.getPackageManager();
        File dir = context.getExternalFilesDir("icons");
        int saved = 0;
        for (ResolveInfo r : pm.queryIntentActivities(new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER), 0)) {
            try {
                Drawable icon = r.loadIcon(pm);
                Bitmap bitmap = Bitmap.createBitmap(96, 96, Bitmap.Config.ARGB_8888);
                icon.setBounds(0, 0, 96, 96);
                icon.draw(new Canvas(bitmap));
                FileOutputStream out = new FileOutputStream(new File(dir, r.activityInfo.packageName + ".png"));
                bitmap.compress(Bitmap.CompressFormat.PNG, 100, out);
                out.close();
                saved++;
            } catch (Exception ignored) { }
        }
        setResultData("ikon=" + saved);
    }
}
