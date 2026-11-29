package com.bumperbeasts.game;

import android.app.Activity;
import android.app.Fragment;
import android.content.Intent;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Matrix;
import android.media.ExifInterface;
import android.net.Uri;
import android.os.Bundle;
import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;

// the profile photo picker (ProfilePhoto.cs calls it): opens the phone's gallery, then saves the picked
// photo as one square JPEG (up to 512 px, turned the right way) in the game's cache folder.
// the game watches "state": 1 = still picking, 2 = done. "result" is then the file, or "" if cancelled
public class PhotoPicker extends Fragment {
    public static volatile int state = 0;
    public static volatile String result = "";
    private static final int ASK = 4721;

    public static void pick(final Activity activity) {
        state = 1;
        result = "";
        activity.runOnUiThread(new Runnable() {
            public void run() {
                try {
                    activity.getFragmentManager().beginTransaction().add(new PhotoPicker(), "bumper_photo").commitAllowingStateLoss();
                } catch (Exception e) {
                    state = 2;
                }
            }
        });
    }

    @Override
    public void onCreate(Bundle saved) {
        super.onCreate(saved);
        try {
            Intent intent = new Intent(Intent.ACTION_GET_CONTENT);
            intent.setType("image/*");
            intent.addCategory(Intent.CATEGORY_OPENABLE);
            startActivityForResult(Intent.createChooser(intent, "Pick a profile photo"), ASK);
        } catch (Exception e) {
            done("");
        }
    }

    @Override
    public void onActivityResult(int request, int code, Intent data) {
        if (request != ASK)
            return;
        String path = "";
        if (code == Activity.RESULT_OK && data != null && data.getData() != null) {
            try {
                path = save(data.getData());
            } catch (Throwable e) {
                path = "";
            }
        }
        done(path);
    }

    private void done(String path) {
        result = path;
        state = 2;
        try {
            getFragmentManager().beginTransaction().remove(this).commitAllowingStateLoss();
        } catch (Exception e) {
        }
    }

    private String save(Uri uri) throws Exception {
        Activity activity = getActivity();
        // read the size first, then load it smaller (a big camera photo would waste memory)
        BitmapFactory.Options bounds = new BitmapFactory.Options();
        bounds.inJustDecodeBounds = true;
        InputStream in = activity.getContentResolver().openInputStream(uri);
        BitmapFactory.decodeStream(in, null, bounds);
        in.close();
        int sample = 1;
        while (Math.min(bounds.outWidth, bounds.outHeight) / (sample * 2) >= 512)
            sample *= 2;
        BitmapFactory.Options options = new BitmapFactory.Options();
        options.inSampleSize = sample;
        in = activity.getContentResolver().openInputStream(uri);
        Bitmap bitmap = BitmapFactory.decodeStream(in, null, options);
        in.close();
        if (bitmap == null)
            return "";

        // turn it the way the camera was held
        int turn = 0;
        try {
            in = activity.getContentResolver().openInputStream(uri);
            ExifInterface exif = new ExifInterface(in);
            in.close();
            int way = exif.getAttributeInt(ExifInterface.TAG_ORIENTATION, ExifInterface.ORIENTATION_NORMAL);
            if (way == ExifInterface.ORIENTATION_ROTATE_90) turn = 90;
            else if (way == ExifInterface.ORIENTATION_ROTATE_180) turn = 180;
            else if (way == ExifInterface.ORIENTATION_ROTATE_270) turn = 270;
        } catch (Exception e) {
        }

        // the middle square, at most 512 px
        int side = Math.min(bitmap.getWidth(), bitmap.getHeight());
        float scale = Math.min(1f, 512f / side);
        Matrix matrix = new Matrix();
        matrix.postScale(scale, scale);
        matrix.postRotate(turn);
        Bitmap square = Bitmap.createBitmap(bitmap, (bitmap.getWidth() - side) / 2, (bitmap.getHeight() - side) / 2, side, side, matrix, true);
        File file = new File(activity.getCacheDir(), "bumper_photo_pick.jpg");
        FileOutputStream out = new FileOutputStream(file);
        square.compress(Bitmap.CompressFormat.JPEG, 92, out);
        out.close();
        return file.getAbsolutePath();
    }
}
