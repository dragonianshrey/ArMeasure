package com.shreyas.armeasure;

import android.app.Activity;
import android.content.ClipData;
import android.content.ContentValues;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.pm.ResolveInfo;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.os.Looper;
import android.provider.MediaStore;
import android.util.Log;

import androidx.core.content.FileProvider;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.util.List;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicReference;

/**
 * Shares files (JPEG screenshots or CSV exports) via FileProvider and best-effort saves JPEGs to Pictures/ArMeasure.
 */
public final class ShareHelper
{
    private static final String TAG = "ArMeasure";

    private ShareHelper() {}

    public static String shareJpeg(Activity activity, String filePath, String displayName)
    {
        if (activity == null)
            return "no activity";
        if (filePath == null || filePath.length() == 0)
            return "no file path";

        String name = (displayName == null || displayName.length() == 0)
                ? new File(filePath).getName()
                : displayName;

        File file = new File(filePath);
        if (!file.exists() || file.length() == 0)
            return "temp file missing";

        String galleryError = saveToGallery(activity, file, name);

        String shareError = startShare(activity, file, name, "image/jpeg", "Share measurement");
        if (shareError == null)
        {
            if (galleryError != null)
            {
                Log.w(TAG, "Share started, gallery save failed: " + galleryError);
                return "ok";
            }
            return "ok";
        }

        if (galleryError == null)
        {
            Log.e(TAG, "Gallery saved but share failed: " + shareError);
            return "saved, share failed: " + shareError;
        }

        Log.e(TAG, "Share failed: " + shareError + " ; gallery: " + galleryError);
        return shareError;
    }

    public static String shareFile(Activity activity, String filePath, String mimeType, String chooserTitle)
    {
        if (activity == null)
            return "no activity";
        if (filePath == null || filePath.length() == 0)
            return "no file path";

        File file = new File(filePath);
        if (!file.exists() || file.length() == 0)
            return "export file missing";

        String mime = (mimeType == null || mimeType.length() == 0) ? "text/csv" : mimeType;
        String title = (chooserTitle == null || chooserTitle.length() == 0) ? "Export measurements" : chooserTitle;
        String shareError = startShare(activity, file, file.getName(), mime, title);
        if (shareError == null)
            return "ok";

        Log.e(TAG, "shareFile failed: " + shareError);
        return shareError;
    }

    static String startShare(final Activity activity, File file, final String displayName, final String mimeType, final String chooserTitle)
    {
        final Uri uri;
        try
        {
            uri = FileProvider.getUriForFile(
                    activity,
                    activity.getPackageName() + ".fileprovider",
                    file);
        }
        catch (Exception e)
        {
            Log.e(TAG, "FileProvider URI failed for " + file.getAbsolutePath(), e);
            return shortReason(e);
        }

        final AtomicReference<String> error = new AtomicReference<String>(null);
        Runnable launch = new Runnable()
        {
            @Override
            public void run()
            {
                try
                {
                    Intent share = new Intent(Intent.ACTION_SEND);
                    share.setType(mimeType);
                    share.putExtra(Intent.EXTRA_STREAM, uri);
                    share.putExtra(Intent.EXTRA_SUBJECT, displayName);
                    share.setClipData(ClipData.newRawUri(displayName, uri));
                    share.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);

                    grantReadToTargets(activity, share, uri);

                    Intent chooser = Intent.createChooser(share, chooserTitle);
                    chooser.setClipData(share.getClipData());
                    chooser.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
                    activity.startActivity(chooser);
                }
                catch (Exception e)
                {
                    Log.e(TAG, "startActivity(share) failed", e);
                    error.set(shortReason(e));
                }
            }
        };

        try
        {
            if (Looper.myLooper() == Looper.getMainLooper())
            {
                launch.run();
            }
            else
            {
                final CountDownLatch latch = new CountDownLatch(1);
                activity.runOnUiThread(new Runnable()
                {
                    @Override
                    public void run()
                    {
                        try
                        {
                            launch.run();
                        }
                        finally
                        {
                            latch.countDown();
                        }
                    }
                });
                if (!latch.await(8, TimeUnit.SECONDS))
                    return "share timed out";
            }
        }
        catch (Exception e)
        {
            Log.e(TAG, "Failed to run share on UI thread", e);
            return shortReason(e);
        }

        return error.get();
    }

    static void grantReadToTargets(Activity activity, Intent share, Uri uri)
    {
        try
        {
            PackageManager pm = activity.getPackageManager();
            List<ResolveInfo> targets = pm.queryIntentActivities(
                    share, PackageManager.MATCH_DEFAULT_ONLY);
            int flags = Intent.FLAG_GRANT_READ_URI_PERMISSION;
            for (int i = 0; i < targets.size(); i++)
            {
                ResolveInfo info = targets.get(i);
                if (info.activityInfo == null)
                    continue;
                activity.grantUriPermission(info.activityInfo.packageName, uri, flags);
            }
        }
        catch (Exception e)
        {
            Log.w(TAG, "grantUriPermission to targets failed", e);
        }
    }

    static String saveToGallery(Activity activity, File file, String displayName)
    {
        try
        {
            if (Build.VERSION.SDK_INT >= 29)
                return saveViaMediaStore(activity, file, displayName);
            return saveViaLegacyFile(activity, file, displayName);
        }
        catch (Exception e)
        {
            Log.e(TAG, "Gallery save failed", e);
            return shortReason(e);
        }
    }

    static String saveViaMediaStore(Activity activity, File file, String displayName) throws Exception
    {
        ContentValues values = new ContentValues();
        values.put(MediaStore.Images.Media.DISPLAY_NAME, displayName);
        values.put(MediaStore.Images.Media.MIME_TYPE, "image/jpeg");
        values.put(MediaStore.Images.Media.RELATIVE_PATH,
                Environment.DIRECTORY_PICTURES + "/ArMeasure");
        values.put(MediaStore.Images.Media.IS_PENDING, 1);

        Uri uri = activity.getContentResolver().insert(
                MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values);
        if (uri == null)
            return "MediaStore insert failed";

        try
        {
            OutputStream out = activity.getContentResolver().openOutputStream(uri);
            if (out == null)
                throw new RuntimeException("openOutputStream failed");
            try
            {
                copyFileTo(file, out);
            }
            finally
            {
                out.close();
            }

            values.clear();
            values.put(MediaStore.Images.Media.IS_PENDING, 0);
            activity.getContentResolver().update(uri, values, null, null);
            return null;
        }
        catch (Exception e)
        {
            try
            {
                activity.getContentResolver().delete(uri, null, null);
            }
            catch (Exception ignored)
            {
            }
            throw e;
        }
    }

    static String saveViaLegacyFile(Activity activity, File file, String displayName) throws Exception
    {
        File dir = new File(
                Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_PICTURES),
                "ArMeasure");
        if (!dir.exists() && !dir.mkdirs())
            return "couldn't create Pictures/ArMeasure";

        File dest = new File(dir, displayName);
        FileOutputStream fos = new FileOutputStream(dest);
        try
        {
            copyFileTo(file, fos);
        }
        finally
        {
            fos.close();
        }

        activity.sendBroadcast(new Intent(
                Intent.ACTION_MEDIA_SCANNER_SCAN_FILE, Uri.fromFile(dest)));
        return null;
    }

    static void copyFileTo(File file, OutputStream out) throws Exception
    {
        FileInputStream in = new FileInputStream(file);
        try
        {
            byte[] buf = new byte[16 * 1024];
            int n;
            while ((n = in.read(buf)) != -1)
                out.write(buf, 0, n);
            out.flush();
        }
        finally
        {
            in.close();
        }
    }

    static String shortReason(Throwable e)
    {
        if (e == null)
            return "unknown error";
        String name = e.getClass().getSimpleName();
        String msg = e.getMessage();
        if (msg == null || msg.length() == 0)
            return name;
        msg = msg.replace('\n', ' ').trim();
        if (msg.length() > 80)
            msg = msg.substring(0, 80);
        return name + ": " + msg;
    }
}
