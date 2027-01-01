package local.ink.diary;

import android.app.*;
import android.content.Intent;
import android.content.pm.*;
import android.net.Uri;
import android.provider.Settings;
import android.widget.Toast;
import java.io.*;
import java.net.URL;
import java.security.MessageDigest;
import javax.net.ssl.HttpsURLConnection;
import org.json.JSONObject;

final class Updater {
    private static final String REPO = "dyou-hub/mimi_toolbox";
    private static final String FEED = "https://raw.githubusercontent.com/" + REPO + "/main/updates/diary-android.json";
    private final Activity activity;
    private boolean working;
    Updater(Activity activity) { this.activity = activity; }

    private void notifyUser(String text) {
        Toast.makeText(activity, text, Toast.LENGTH_LONG).show();
    }

    private void run(RunnableTask task) {
        if (working) return;
        working = true;
        new Thread(() -> {
            Runnable result;
            try { result = task.run(); }
            catch (Exception error) { result = () -> notifyUser("更新失败，请检查网络或稍后重试"); }
            Runnable callback = result;
            activity.runOnUiThread(() -> {
                working = false;
                if (!activity.isFinishing() && !activity.isDestroyed()) callback.run();
            });
        }).start();
    }
    interface RunnableTask { Runnable run() throws Exception; }

    private static void download(String address, OutputStream output, long limit) throws IOException {
        HttpsURLConnection connection = (HttpsURLConnection)new URL(address).openConnection();
        connection.setConnectTimeout(12000);
        connection.setReadTimeout(20000);
        connection.setUseCaches(false);
        try (InputStream stream = connection.getInputStream()) {
            byte[] buffer = new byte[8192];
            int length;
            while ((length = stream.read(buffer)) != -1) {
                limit -= length;
                if (limit < 0) throw new IOException();
                output.write(buffer, 0, length);
            }
        } finally { connection.disconnect(); }
    }

    void check() {
        notifyUser("正在检查更新…");
        run(() -> {
            ByteArrayOutputStream bytes = new ByteArrayOutputStream();
            download(FEED, bytes, 65536);
            JSONObject feed = new JSONObject(bytes.toString("UTF-8"));
            String version = feed.getString("version");
            int code = feed.getInt("versionCode");
            if (feed.getInt("schemaVersion") != 1 || !"diary-android".equals(feed.getString("appId"))
                || !version.matches("[0-9]+\\.[0-9]+\\.[0-9]+")) throw new IOException();
            if (code <= activity.getPackageManager().getPackageInfo(activity.getPackageName(), 0).getLongVersionCode())
                return () -> notifyUser("已是最新版本");
            return () -> new AlertDialog.Builder(activity).setTitle("拾日 " + version)
                .setMessage(feed.optString("notes"))
                .setNegativeButton("稍后", null)
                .setPositiveButton("下载更新", (dialog, which) -> fetch(feed, version, code)).show();
        });
    }

    private void fetch(JSONObject feed, String version, int code) {
        notifyUser("正在下载更新…");
        run(() -> {
            String address = "https://github.com/" + REPO + "/releases/download/diary-v" + version + "/Diary.apk";
            long size = feed.getLong("sizeBytes");
            if (!address.equals(feed.getString("downloadUrl")) || size <= 0 || size > 64 * 1024 * 1024)
                throw new IOException();
            File apk = UpdateFile.file(activity);
            MessageDigest hash = MessageDigest.getInstance("SHA-256");
            try (OutputStream stream = new java.security.DigestOutputStream(new FileOutputStream(apk), hash)) {
                download(address, stream, size);
            }
            StringBuilder hex = new StringBuilder();
            for (byte b : hash.digest()) hex.append(String.format("%02x", b & 255));
            PackageInfo info = activity.getPackageManager().getPackageArchiveInfo(apk.getPath(), 0);
            if (!hex.toString().equalsIgnoreCase(feed.getString("sha256")) || apk.length() != size ||
                info == null || !activity.getPackageName().equals(info.packageName) || info.getLongVersionCode() != code)
                throw new IOException();
            return this::install;
        });
    }

    void resumeInstall() {
        if (activity.getPackageManager().canRequestPackageInstalls()) install();
        else notifyUser("未授权安装，已取消更新");
    }
    private void install() {
        if (!activity.getPackageManager().canRequestPackageInstalls()) {
            activity.startActivityForResult(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                Uri.parse("package:" + activity.getPackageName())), 2);
            return;
        }
        activity.startActivity(new Intent(Intent.ACTION_VIEW)
            .setDataAndType(UpdateFile.URI, "application/vnd.android.package-archive")
            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION));
    }
}
