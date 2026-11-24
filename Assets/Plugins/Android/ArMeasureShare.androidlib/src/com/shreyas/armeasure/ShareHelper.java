package com.shreyas.armeasure;

import android.app.Activity;
import android.content.ContentValues;
import android.content.Intent;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.provider.MediaStore;

import androidx.core.content.FileProvider;

import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStream;

public final class ShareHelper
{
    private ShareHelper() {}

    public static String saveJpegAndShare(Activity activity, byte[] jpeg, String displayName)
    {
        if (activity == null || jpeg == null || jpeg.length == 0)
            return "invalid arguments";

        try
        {
            Uri uri;
            if (Build.VERSION.SDK_INT >= 29)
            {
                ContentValues values = new ContentValues();
                values.put(MediaStore.Images.Media.DISPLAY_NAME, displayName);
                values.put(MediaStore.Images.Media.MIME_TYPE, "image/jpeg");
                values.put(MediaStore.Images.Media.RELATIVE_PATH,
                        Environment.DIRECTORY_PICTURES + "/ArMeasure");
                values.put(MediaStore.Images.Media.IS_PENDING, 1);

                uri = activity.getContentResolver().insert(
                        MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values);
                if (uri == null)
                    return "MediaStore insert failed";

                OutputStream out = activity.getContentResolver().openOutputStream(uri);
                if (out == null)
                    return "openOutputStream failed";
                try
                {
                    out.write(jpeg);
                    out.flush();
                }
                finally
                {
                    out.close();
                }

                values.clear();
                values.put(MediaStore.Images.Media.IS_PENDING, 0);
                activity.getContentResolver().update(uri, values, null, null);
            }
            else
            {
                File dir = new File(
                        Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_PICTURES),
                        "ArMeasure");
                if (!dir.exists() && !dir.mkdirs())
                    return "could not create Pictures/ArMeasure";

                File file = new File(dir, displayName);
                FileOutputStream fos = new FileOutputStream(file);
                try
                {
                    fos.write(jpeg);
                    fos.flush();
                }
                finally
                {
                    fos.close();
                }

                activity.sendBroadcast(new Intent(Intent.ACTION_MEDIA_SCANNER_SCAN_FILE, Uri.fromFile(file)));
                uri = FileProvider.getUriForFile(
                        activity,
                        activity.getPackageName() + ".fileprovider",
                        file);
            }

            final Uri shareUri = uri;
            activity.runOnUiThread(new Runnable()
            {
                @Override
                public void run()
                {
                    Intent share = new Intent(Intent.ACTION_SEND);
                    share.setType("image/jpeg");
                    share.putExtra(Intent.EXTRA_STREAM, shareUri);
                    share.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                    activity.startActivity(Intent.createChooser(share, "Share measurement"));
                }
            });

            return "ok";
        }
        catch (Exception e)
        {
            return e.toString();
        }
    }
}
