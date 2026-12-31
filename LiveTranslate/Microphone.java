package local.live.translate;

import android.media.AudioFormat;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import com.k2fsa.sherpa.onnx.*;
import java.util.Arrays;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

final class Microphone {
    private static final int RATE = 16000;
    private static final int FRAME = RATE / 20;
    private final Main activity;
    private final ExecutorService decoder = Executors.newSingleThreadExecutor();
    private OfflineRecognizer recognizer;
    private String loadedLanguage;
    private volatile Session session;
    private volatile Session finishing;

    Microphone(Main activity) {
        this.activity = activity;
    }

    void start(String language) {
        Session current = new Session();
        finishing = null;
        session = current;
        decoder.execute(() -> {
            if (session != current) return;
            try {
                if (!language.equals(loadedLanguage)) {
                    release();
                    OfflineWhisperModelConfig whisper = new OfflineWhisperModelConfig();
                    whisper.setEncoder("tiny-encoder.int8.onnx");
                    whisper.setDecoder("tiny-decoder.int8.onnx");
                    whisper.setLanguage(language);
                    whisper.setTask("transcribe");
                    OfflineRecognizerConfig config = new OfflineRecognizerConfig();
                    OfflineModelConfig model = config.getModelConfig();
                    model.setWhisper(whisper);
                    model.setTokens("tiny-tokens.txt");
                    model.setNumThreads(3);
                    recognizer = new OfflineRecognizer(activity.getAssets(), config);
                    loadedLanguage = language;
                }
                if (session == current) new Thread(current::record, "microphone").start();
            } catch (RuntimeException | LinkageError error) {
                current.fail("语音模型加载失败，请重新安装应用");
            }
        });
    }

    void stop(boolean finish) {
        finishing = finish ? session : null;
        session = null;
    }

    private void release() {
        if (recognizer != null) recognizer.release();
        recognizer = null;
        loadedLanguage = null;
    }

    void close() {
        stop(false);
        decoder.execute(this::release);
        decoder.shutdown();
    }

    private final class Session {
        final float[] audio = new float[RATE * 8];
        int length, silence, voiced, sincePreview;
        volatile boolean decoding;

        void fail(String message) {
            activity.ui.post(() -> {
                if (session != this) return;
                activity.stop();
                activity.status.setText(message);
            });
        }

        void record() {
            AudioRecord recorder = null;
            try {
                int minimum = AudioRecord.getMinBufferSize(RATE, AudioFormat.CHANNEL_IN_MONO,
                    AudioFormat.ENCODING_PCM_16BIT);
                if (minimum <= 0) throw new IllegalStateException();
                recorder = new AudioRecord(MediaRecorder.AudioSource.MIC, RATE,
                    AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT,
                    Math.max(minimum, RATE / 2));
                if (recorder.getState() != AudioRecord.STATE_INITIALIZED) throw new IllegalStateException();
                recorder.startRecording();
                if (recorder.getRecordingState() != AudioRecord.RECORDSTATE_RECORDING)
                    throw new IllegalStateException();
                short[] frame = new short[FRAME];
                while (session == this) {
                    int count = recorder.read(frame, 0, frame.length);
                    if (count <= 0) throw new IllegalStateException();
                    process(frame, count);
                }
            } catch (RuntimeException error) {
                fail("麦克风无法录音，请检查权限和其他录音应用");
            } finally {
                if (recorder != null) recorder.release();
                if (finishing == this && voiced >= RATE / 5)
                    decode(Arrays.copyOf(audio, length), true);
            }
        }

        void process(short[] frame, int count) {
            double energy = 0;
            for (int i = 0; i < count; i++) energy += (double) frame[i] * frame[i];
            double rms = Math.sqrt(energy / count) / 32768;
            boolean speech = rms > 0.004;
            int volume = Math.min(100, (int)(Math.sqrt(rms) * 320));
            activity.ui.post(() -> {
                if (session == this) {
                    activity.level.setProgress(volume);
                    activity.micStatus.setText(decoding ? "正在识别语音…" :
                        speech ? "已收到声音" : "麦克风已开启 · 等待说话");
                }
            });
            if (speech) {
                if (voiced == 0) sincePreview = 0;
                silence = 0;
                voiced += count;
            } else {
                silence += count;
            }
            if (voiced == 0) {
                // Keep a short lead-in for quiet consonants at the start of a word.
                if (length >= FRAME * 4) {
                    System.arraycopy(audio, FRAME, audio, 0, length - FRAME);
                    length -= FRAME;
                }
            }
            for (int i = 0; i < count; i++) audio[length++] = frame[i] / 32768f;
            sincePreview += count;
            if (voiced == 0) return;
            boolean end = silence >= RATE * 0.45 || length >= audio.length - FRAME;
            if (end || (!decoding && sincePreview >= RATE * 1.25 && voiced >= RATE / 2)) {
                if (voiced >= RATE / 5) decode(Arrays.copyOf(audio, length), end);
                sincePreview = 0;
                if (end) length = silence = voiced = 0;
            }
        }

        void decode(float[] samples, boolean end) {
            if (session != this && finishing != this) return;
            decoding = true;
            if (decoder.isShutdown()) return;
            decoder.execute(() -> {
                if (session != this && finishing != this) return;
                try {
                    OfflineStream stream = recognizer.createStream();
                    String text;
                    try {
                        stream.acceptWaveform(samples, RATE);
                        recognizer.decode(stream);
                        text = recognizer.getResult(stream).getText().trim();
                    } finally {
                        stream.release();
                    }
                    activity.ui.post(() -> {
                        if (session != this && (finishing != this || !end)) return;
                        if (!text.isEmpty()) activity.accept(text, end);
                        else if (end && activity.active != null)
                            activity.accept(activity.active.source, true);
                    });
                } catch (RuntimeException error) {
                    fail("语音识别失败，请重新开始听译");
                } finally {
                    decoding = false;
                }
            });
        }
    }
}
