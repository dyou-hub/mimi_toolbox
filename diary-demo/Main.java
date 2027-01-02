package local.ink.diary;

import android.app.Activity;
import android.content.*;
import android.net.Uri;
import android.os.Bundle;
import android.provider.MediaStore;
import android.util.Base64;
import android.util.Base64InputStream;
import android.view.WindowInsets;
import android.webkit.*;
import android.widget.Toast;
import android.widget.FrameLayout;
import android.view.WindowInsetsController;
import java.io.IOException;
import java.io.ByteArrayInputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;

public class Main extends Activity {
    private WebView page;
    private final Updater updater = new Updater(this);
    private ValueCallback<Uri[]> picker;
    private static final String HOME = "https://diary.local/index.html";

    public void onCreate(Bundle state) {
        super.onCreate(state);
        page = new WebView(this);
        page.setBackgroundColor(0xfff8f8f6);
        FrameLayout root = new FrameLayout(this);
        root.setBackgroundColor(0xfff8f8f6);
        root.addView(page, new FrameLayout.LayoutParams(
            FrameLayout.LayoutParams.MATCH_PARENT, FrameLayout.LayoutParams.MATCH_PARENT));
        int minimumTop = Math.round(40 * getResources().getDisplayMetrics().density);
        root.setPadding(0, minimumTop, 0, 0);
        root.setOnApplyWindowInsetsListener((view, insets) -> {
            android.graphics.Insets edges = insets.getInsets(
                WindowInsets.Type.systemBars() | WindowInsets.Type.ime() | WindowInsets.Type.displayCutout());
            view.setPadding(edges.left, Math.max(minimumTop, edges.top), edges.right, edges.bottom);
            return WindowInsets.CONSUMED;
        });
        setContentView(root);
        root.post(() -> {
            int darkIcons = WindowInsetsController.APPEARANCE_LIGHT_STATUS_BARS;
            WindowInsetsController controller = root.getWindowInsetsController();
            if (controller != null) controller.setSystemBarsAppearance(darkIcons, darkIcons);
            root.requestApplyInsets();
        });
        page.getSettings().setJavaScriptEnabled(true);
        page.getSettings().setDomStorageEnabled(true);
        page.addJavascriptInterface(new Object() {
            @JavascriptInterface public void checkUpdate() {
                runOnUiThread(() -> updater.check());
            }
            @JavascriptInterface public boolean saveImage(String name, String encoded) {
                if (!name.matches("[0-9]{4}-[0-9]{2}-[0-9]{2}\\.png")) return false;
                ContentResolver resolver = getContentResolver();
                ContentValues values = new ContentValues();
                values.put(MediaStore.Images.Media.DISPLAY_NAME, name);
                values.put(MediaStore.Images.Media.MIME_TYPE, "image/png");
                values.put(MediaStore.Images.Media.RELATIVE_PATH, "Pictures/Diary");
                values.put(MediaStore.Images.Media.IS_PENDING, 1);
                Uri uri = null;
                try {
                    uri = resolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values);
                    if (uri == null) return false;
                    try (OutputStream out = resolver.openOutputStream(uri);
                         Base64InputStream input = new Base64InputStream(
                             new ByteArrayInputStream(encoded.getBytes(StandardCharsets.US_ASCII)), Base64.DEFAULT)) {
                        if (out == null) throw new IOException();
                        byte[] buffer = new byte[8192];
                        int length;
                        while ((length = input.read(buffer)) != -1) out.write(buffer, 0, length);
                    }
                    values.clear();
                    values.put(MediaStore.Images.Media.IS_PENDING, 0);
                    if (resolver.update(uri, values, null, null) == 0) throw new IOException();
                    return true;
                } catch (IOException | RuntimeException error) {
                    if (uri != null) resolver.delete(uri, null, null);
                    return false;
                }
            }
            @JavascriptInterface public void copy(String text) {
                runOnUiThread(() -> {
                    getSystemService(ClipboardManager.class).setPrimaryClip(ClipData.newPlainText("日记", text));
                    Toast.makeText(Main.this, "已复制正文", Toast.LENGTH_SHORT).show();
                });
            }
            @JavascriptInterface public void share(String text) {
                runOnUiThread(() -> startActivity(Intent.createChooser(new Intent(Intent.ACTION_SEND)
                    .setType("text/plain").putExtra(Intent.EXTRA_TEXT, text), "分享正文")));
            }
        }, "Phone");
        page.setWebViewClient(new WebViewClient() {
            public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest request) {
                if (HOME.equals(request.getUrl().toString())) {
                    try {
                        return new WebResourceResponse("text/html", "UTF-8", getAssets().open("index.html"));
                    } catch (IOException e) { throw new IllegalStateException(e); }
                }
                return new WebResourceResponse("text/plain", "UTF-8", null);
            }
        });
        page.setWebChromeClient(new WebChromeClient() {
            public boolean onShowFileChooser(WebView view, ValueCallback<Uri[]> callback, FileChooserParams params) {
                if (picker != null) picker.onReceiveValue(null);
                picker = callback;
                Intent intent = new Intent(Intent.ACTION_GET_CONTENT).setType("image/*")
                    .addCategory(Intent.CATEGORY_OPENABLE).putExtra(Intent.EXTRA_ALLOW_MULTIPLE, true);
                startActivityForResult(intent, 1);
                return true;
            }
        });
        page.loadUrl(HOME);
    }

    protected void onActivityResult(int code, int result, Intent data) {
        super.onActivityResult(code, result, data);
        if (code == 2) {
            updater.resumeInstall();
            return;
        }
        if (code != 1 || picker == null) return;
        Uri[] files = null;
        if (result == RESULT_OK && data != null) {
            ClipData items = data.getClipData();
            if (items != null) {
                files = new Uri[items.getItemCount()];
                for (int i = 0; i < files.length; i++) files[i] = items.getItemAt(i).getUri();
            } else if (data.getData() != null) files = new Uri[]{data.getData()};
        }
        picker.onReceiveValue(files);
        picker = null;
    }

    public void onBackPressed() {
        page.evaluateJavascript("back()", result -> {
            if ("false".equals(result)) finish();
        });
    }
}
