package local.live.translate;

import android.app.*;
import android.os.*;
import android.content.*;
import android.content.pm.PackageManager;
import android.graphics.*;
import android.speech.*;
import android.view.*;
import android.widget.*;
import java.io.*;
import java.net.*;
import java.util.*;
import java.util.concurrent.*;
import org.json.*;

public class Main extends Activity implements RecognitionListener {
    final Handler ui = new Handler(Looper.getMainLooper());
    final ExecutorService worker = Executors.newSingleThreadExecutor();
    final String key = UUID.randomUUID().toString();
    String address;
    File model;
    volatile java.lang.Process engine;
    volatile boolean closed;
    SpeechRecognizer recognizer;
    boolean listening, ready, busy;
    String language = "English";
    TextView status;
    Button start, setup, english, japanese;
    EditText input;
    LinearLayout transcript;
    ScrollView scroll;
    Line active;
    final ArrayDeque<Line> queue = new ArrayDeque<>();

    static class Line {
        String source = "", previous = "", translation = "";
        TextView from, to;

    }

    int dp(int n) {
        return Math.round(n * getResources().getDisplayMetrics().density);
    }

    TextView label(LinearLayout parent, String text, int size, int color) {
        TextView view = new TextView(this);
        view.setText(text);
        view.setTextColor(color);
        view.setTextSize(size);
        view.setPadding(0,dp(6),0,dp(6));
        parent.addView(view);
        return view;
    }

    Button button(LinearLayout parent, String text, View.OnClickListener action) {
        Button view = new Button(this);
        view.setText(text);
        view.setTextSize(16);
        view.setOnClickListener(action);
        parent.addView(view, new LinearLayout.LayoutParams(0,dp(53),1));
        return view;
    }

    LinearLayout row(LinearLayout parent) {
        LinearLayout view = new LinearLayout(this);
        parent.addView(view);
        return view;
    }

    public void onCreate(Bundle saved) {
        super.onCreate(saved);
        model = new File(getFilesDir(),"model.gguf");
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setBackgroundColor(0xfff4f7f6);
        root.setPadding(dp(20),dp(12),dp(20),dp(12));
        root.setOnApplyWindowInsetsListener((v,i)->{
            v.setPadding(dp(20),i.getSystemWindowInsetTop()+dp(10),dp(20),i.getSystemWindowInsetBottom()+dp(10));
            return i;
        });
        setContentView(root);
        Button update = new Button(this);
        update.setVisibility(View.GONE);
        root.addView(update);
        Updates.check(this, update);
        label(root,"随声翻译",28,0xff123932).setTypeface(Typeface.DEFAULT_BOLD);
        LinearLayout choices = row(root);
        english = button(choices,"英语 → 中文",v->select("English"));
        japanese = button(choices,"日语 → 中文",v->select("Japanese"));
        status = label(root,"首次使用请选择 Hy-MT2 的 GGUF 文件",14,0xff35685d);
        scroll = new ScrollView(this);
        transcript = new LinearLayout(this);
        transcript.setOrientation(LinearLayout.VERTICAL);
        scroll.addView(transcript);
        root.addView(scroll,new LinearLayout.LayoutParams(-1,0,1));
        LinearLayout manual = row(root);
        input = new EditText(this);
        input.setSingleLine(true);
        input.setHint("输入一句话试译");
        manual.addView(input,new LinearLayout.LayoutParams(0,dp(54),1));
        button(manual,"翻译",v->{
            String text = input.getText().toString().trim();
            if (!ready || text.isEmpty()) return;
            stop();
            accept(text,true);
            input.setText("");
        });
        LinearLayout actions = row(root);
        setup = button(actions,"导入模型",v->{
            startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT)
                    .addCategory(Intent.CATEGORY_OPENABLE).setType("*/*"),1);
        });
        start = button(actions,"开始听译",v->{
            if(listening) stop();
            else if(checkSelfPermission(android.Manifest.permission.RECORD_AUDIO)!=PackageManager.PERMISSION_GRANTED)
                requestPermissions(new String[]{android.Manifest.permission.RECORD_AUDIO},2);
            else listen();
        });
        start.setEnabled(false);
        input.setEnabled(false);
        select(language);
        if(model.exists()) load();
    }

    void select(String value) {
        stop();
        language = value;
        english.setEnabled(!value.equals("English"));
        japanese.setEnabled(!value.equals("Japanese"));
    }

    public void onRequestPermissionsResult(int code,String[] permissions,int[] results) {
        if(results.length>0 && results[0]==PackageManager.PERMISSION_GRANTED) listen();
        else status.setText("请允许麦克风权限");
    }

    protected void onActivityResult(int code,int result,Intent data) {
        if(code!=1 || result!=RESULT_OK || data==null) return;
        setup.setEnabled(false);
        status.setText("正在复制模型，请保持应用打开…");
        worker.execute(()->{
            File temp = new File(getFilesDir(),"import.part");
            try(InputStream in = new BufferedInputStream(getContentResolver().openInputStream(data.getData()));
                OutputStream out = new FileOutputStream(temp)) {
                byte[] buffer = new byte[1024*1024];
                int count = in.read(buffer);
                if(count<4 || !"GGUF".equals(new String(buffer,0,4,"US-ASCII"))) throw new IOException("请选择 GGUF 文件");
                while(count>0) {
                    out.write(buffer,0,count);
                    count = in.read(buffer);
                }
                if(temp.length()!=1069288640L || !temp.renameTo(model)) throw new IOException("文件不完整或空间不足");
                ui.post(this::load);
            } catch(Exception e) {
                temp.delete();
                ui.post(()->{ status.setText("导入失败 "+e.getMessage()); setup.setEnabled(true); });
            }
        });
    }

    void load() {
        setup.setEnabled(false);
        status.setText("正在加载本地模型…");
        worker.execute(()->{
            try {
                int port;
                try(ServerSocket socket = new ServerSocket(0,1,InetAddress.getByName("127.0.0.1"))) {
                    port = socket.getLocalPort();
                }
                address = "http://127.0.0.1:"+port;
                String lib = getApplicationInfo().nativeLibraryDir;
                ProcessBuilder builder = new ProcessBuilder(lib+"/libserver.so","-m",model.getAbsolutePath(),
                    "--host","127.0.0.1","--port",""+port,"--api-key",key,"-c","1024","-np","1",
                    "-t","4","-ngl","0","--no-webui","--no-warmup");
                builder.environment().put("LD_LIBRARY_PATH",lib);
                builder.redirectErrorStream(true);
                builder.redirectOutput(new File(getFilesDir(),"engine.log"));
                engine = builder.start();
                if(closed) engine.destroy();
                for(int i=0;i<240 && engine.isAlive();i++) {
                    try {
                        if(request("/health",null,null).getString("status").equals("ok")) {
                            ui.post(()->{
                                ready=true;
                                setup.setVisibility(View.GONE);
                                start.setEnabled(true);
                                input.setEnabled(true);
                                status.setText("模型就绪 · 点击开始听译");
                            });
                            return;
                        }
                    } catch(IOException ignored) {}
                    Thread.sleep(250);
                }
                throw new IOException("推理服务启动失败");
            } catch(Exception e) {
                if(engine!=null) engine.destroy();
                ui.post(()->{
                    status.setText("模型加载失败 "+e.getMessage());
                    setup.setText("重新导入");
                    setup.setEnabled(true);
                });
            }
        });
    }

    JSONObject request(String path, JSONObject body, Line line) throws Exception {
        HttpURLConnection connection = (HttpURLConnection)new URL(address+path).openConnection(Proxy.NO_PROXY);
        connection.setConnectTimeout(1000);
        connection.setReadTimeout(30000);
        connection.setRequestProperty("Authorization","Bearer "+key);
        try {
            if(body!=null) {
                connection.setDoOutput(true);
                connection.setRequestProperty("Content-Type","application/json");
                try(OutputStream out=connection.getOutputStream()) {
                    out.write(body.toString().getBytes("UTF-8"));
                }
            }
            try(BufferedReader reader=new BufferedReader(new InputStreamReader(connection.getInputStream(),"UTF-8"))) {
                if(line==null) return new JSONObject(reader.readLine());
                StringBuilder output = new StringBuilder();
                String event;
                while((event=reader.readLine())!=null) {
                    if(!event.startsWith("data:")) continue;
                    String data=event.substring(5).trim();
                    if(data.equals("[DONE]")) break;
                    JSONObject packet=new JSONObject(data);
                    if(packet.has("error")) throw new IOException("推理失败");
                    output.append(packet.optString("content",""));
                    String partial=output.toString().trim();
                    if(!partial.isEmpty()) ui.post(()->line.to.setText(partial));
                    if(packet.optBoolean("stop")) break;
                }
                if(output.length()==0) throw new IOException("空译文");
                return new JSONObject().put("content",output.toString());
            }
        } finally { connection.disconnect(); }
    }

    void listen() {
        if(!ready || closed) return;
        if(!SpeechRecognizer.isRecognitionAvailable(this)) {
            status.setText("系统缺少语音识别服务，可使用文字试译");
            return;
        }
        listening=true;
        start.setText("停止");
        if(recognizer==null) {
            recognizer=SpeechRecognizer.createSpeechRecognizer(this);
            recognizer.setRecognitionListener(this);
        }
        recognizer.startListening(new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH)
            .putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL,RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
            .putExtra(RecognizerIntent.EXTRA_LANGUAGE,language.equals("English")?"en-US":"ja-JP")
            .putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS,true));
        status.setText("正在聆听…");
    }

    void stop() {
        listening=false;
        if(recognizer!=null) {
            recognizer.destroy();
            recognizer=null;
        }
        if(active!=null) accept(active.source,true);
        start.setText("开始听译");
    }

    void receive(Bundle results,boolean end) {
        if(!listening) return;
        ArrayList<String> matches=results.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION);
        if(matches!=null && !matches.isEmpty()) accept(matches.get(0),end);
        else if(end && active!=null) accept(active.source,true);
        if(end) ui.postDelayed(()->{if(listening) listen();},160);
    }

    public void onPartialResults(Bundle results){ receive(results,false); }
    public void onResults(Bundle results){ receive(results,true); }
    public void onError(int error) {
        if(!listening) return;
        if(error==SpeechRecognizer.ERROR_NO_MATCH || error==SpeechRecognizer.ERROR_SPEECH_TIMEOUT) {
            if(active!=null) accept(active.source,true);
            ui.postDelayed(()->{if(listening) listen();},350);
        } else {
            stop();
            status.setText("语音识别中断（"+error+"），请检查语音服务和语言支持");
        }
    }
    public void onReadyForSpeech(Bundle b){}
    public void onBeginningOfSpeech(){}
    public void onRmsChanged(float db){}
    public void onBufferReceived(byte[] b){}
    public void onEndOfSpeech(){}
    public void onEvent(int type,Bundle b){}

    void accept(String source, boolean end) {
        if(source.trim().isEmpty()) return;
        if(active==null) {
            active=new Line();
            active.from=label(transcript,"",16,0xff506761);
            active.to=label(transcript,"翻译中…",23,0xff0b453a);
            active.to.setPadding(0,0,0,dp(18));
            active.from.setTag(language);
        }
        active.source=source;
        active.from.setText(source);
        if(!queue.contains(active)) queue.add(active);
        if(end) active=null;
        scroll.post(()->scroll.fullScroll(View.FOCUS_DOWN));
        dispatch();
    }

    void dispatch() {
        if(busy || closed) return;
        Line line=queue.poll();
        if(line==null) return;
        String source=line.source;
        if(source.equals(line.previous)) {
            dispatch();
            return;
        }
        busy=true;
        String text=Prompt.prompt((String)line.from.getTag(),source,line.previous,line.translation);
        worker.execute(()->{
            long time=SystemClock.elapsedRealtime();
            try {
                JSONObject body=new JSONObject().put("prompt",text).put("cache_prompt",true)
                    .put("stream",true).put("temperature",0).put("n_predict",192).put("stop",new JSONArray().put("<｜hy_end▁of▁sentence｜>"));
                String translated=request("/completion",body,line).getString("content").trim();
                long elapsed=SystemClock.elapsedRealtime()-time;
                ui.post(()->{
                    line.previous=source;
                    line.translation=translated;
                    line.to.setText(translated);
                    status.setText((listening?"听译中":"已翻译")+" · "+elapsed+" ms");
                    scroll.post(()->scroll.fullScroll(View.FOCUS_DOWN));
                    busy=false;
                    dispatch();
                });
            } catch(Exception e) {
                ui.post(()->{
                    line.to.setText("翻译失败，请重试");
                    busy=false;
                    dispatch();
                });
            }
        });
    }

    protected void onPause(){ stop(); super.onPause(); }
    protected void onDestroy(){
        closed=true;
        worker.shutdownNow();
        if(engine!=null) engine.destroy();
        super.onDestroy();
    }
}
