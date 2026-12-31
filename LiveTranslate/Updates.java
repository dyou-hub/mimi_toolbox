package local.live.translate;

import android.content.Intent;
import android.net.Uri;
import android.widget.Button;
import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.nio.charset.StandardCharsets;
import org.json.JSONObject;

final class Updates {
    private static final String REPO = "dyou-hub/mimi_toolbox";
    private static final String MANIFEST = "https://raw.githubusercontent.com/" + REPO
        + "/main/updates/live-translate.json";

    static void check(Main activity, Button banner) {
        new Thread(() -> {
            try {
                int installed = activity.getPackageManager()
                    .getPackageInfo(activity.getPackageName(), 0).versionCode;
                JSONObject update = readManifest();
                if (update.getInt("schemaVersion") != 1 ||
                    !"live-translate".equals(update.getString("appId")) ||
                    update.getInt("versionCode") <= installed) return;

                String version = update.getString("version");
                if (!version.matches("[0-9]+[.][0-9]+[.][0-9]+")) return;
                String download = "https://github.com/" + REPO
                    + "/releases/download/live-translate-v" + version + "/LiveTranslate.apk";
                if (!download.equals(update.getString("downloadUrl"))) return;

                activity.runOnUiThread(() -> {
                    if (activity.isFinishing() || activity.isDestroyed()) return;
                    banner.setText("发现新版 " + version + " · 下载 APK");
                    banner.setOnClickListener(v -> {
                        try {
                            activity.startActivity(new Intent(Intent.ACTION_VIEW, Uri.parse(download)));
                        } catch (android.content.ActivityNotFoundException e) {
                            banner.setText("请安装浏览器后重试");
                        }
                    });
                    banner.setVisibility(Button.VISIBLE);
                });
            } catch (Exception ignored) {
                // 离线或清单不可用时，保留本地听译功能。
            }
        }, "update-check").start();
    }

    private static JSONObject readManifest() throws Exception {
        HttpURLConnection http = (HttpURLConnection) new URL(MANIFEST).openConnection();
        http.setConnectTimeout(5000);
        http.setReadTimeout(5000);
        http.setUseCaches(false);
        http.setInstanceFollowRedirects(false);
        try {
            if (http.getResponseCode() != 200) throw new java.io.IOException();
            try (InputStream in = http.getInputStream()) {
                ByteArrayOutputStream bytes = new ByteArrayOutputStream();
                byte[] buffer = new byte[1024];
                int count;
                while ((count = in.read(buffer)) != -1) {
                    if (bytes.size() + count > 16384) throw new java.io.IOException();
                    bytes.write(buffer, 0, count);
                }
                return new JSONObject(new String(bytes.toByteArray(), StandardCharsets.UTF_8));
            }
        } finally {
            http.disconnect();
        }
    }
}
