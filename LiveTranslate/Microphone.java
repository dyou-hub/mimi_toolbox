package local.live.translate;

import android.media.AudioFormat;
import android.media.AudioRecord;
import android.media.MediaRecorder;
import com.k2fsa.sherpa.onnx.*;
import java.util.Arrays;
import android.media.audiofx.NoiseSuppressor;
import java.io.IOException;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

final class Microphone {
    private static final int RATE = 16000;
    private static final int FRAME = RATE / 20;
    private final Main activity;
    private final ExecutorService decoder = Executors.newSingleThreadExecutor();
    private OfflineRecognizer recognizer;
    private String loadedLanguage;
    private Denoiser denoiser;
    private Speaker speaker;
    private volatile Session session;
    private volatile Session finishing;

    Microphone(Main activity) {
        this.activity = activity;
    }

    void start(String language, boolean reduceNoise, boolean focus) {
        Session current = new Session(reduceNoise, focus);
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
                if (reduceNoise && denoiser == null)
                    denoiser = new Denoiser(activity.getAssets().open("denoise.bin"));
                if (focus && speaker == null) speaker = new Speaker(activity.getAssets());
                if (session == current) new Thread(current::record, "microphone").start();
            } catch (IOException | RuntimeException | LinkageError error) {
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
        decoder.execute(() -> {
            release();
            if (speaker != null) speaker.release();
        });
        decoder.shutdown();
    }

    private final class Session {
        final boolean reduceNoise, focus;
        volatile boolean enrolled;
        volatile boolean decoding;
        volatile String message = "";
        double noiseFloor = 0.0005;
        double previous, filtered;
        final float[] audio = new float[RATE * 8];
        int length, silence, voiced, sincePreview;
        Session(boolean reduceNoise, boolean focus) {
            this.reduceNoise = reduceNoise;
            this.focus = focus;
        }

        void fail(String message) {
            activity.ui.post(() -> {
                if (session != this) return;
                activity.stop();
                activity.status.setText(message);
            });
        }

        void record() {
            AudioRecord recorder = null;
            NoiseSuppressor suppressor = null;
            try {
                int minimum = AudioRecord.getMinBufferSize(RATE, AudioFormat.CHANNEL_IN_MONO,
                    AudioFormat.ENCODING_PCM_16BIT);
                if (minimum <= 0) throw new IllegalStateException();
                recorder = new AudioRecord(MediaRecorder.AudioSource.MIC, RATE,
                    AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT,
                    Math.max(minimum, RATE / 2));
                if (recorder.getState() != AudioRecord.STATE_INITIALIZED) throw new IllegalStateException();
                if (reduceNoise && NoiseSuppressor.isAvailable()) {
                    try {
                        suppressor = NoiseSuppressor.create(recorder.getAudioSessionId());
                        if (suppressor != null) suppressor.setEnabled(true);
                    } catch (RuntimeException ignored) {
                        // The software mask also works on devices without a hardware effect.
                    }
                }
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
                if (suppressor != null) suppressor.release();
                if (recorder != null) recorder.release();
                if (finishing == this && (!focus || enrolled) && voiced >= RATE / 5)
                    decode(Arrays.copyOf(audio, length), true);
            }
        }

        void process(short[] frame, int count) {
            double energy = 0;
            for (int i = 0; i < count; i++) {
                double value = frame[i] / 32768.0;
                filtered = value - previous + 0.965 * filtered;
                previous = value;
                frame[i] = (short)Math.max(-32768, Math.min(32767, filtered * 32768));
                energy += filtered * filtered;
            }
            double rms = Math.sqrt(energy / count);
            double threshold = Math.max(0.00065, noiseFloor * 2.1);
            boolean speech = rms > threshold;
            if (rms < noiseFloor) noiseFloor += (rms - noiseFloor) * 0.12;
            else noiseFloor += (Math.min(rms, 0.02) - noiseFloor) * (speech ? 0.003 : 0.04);
            if (speech) message = "";
            int volume = Math.min(100, (int)(Math.sqrt(rms) * 320));
            activity.ui.post(() -> {
                if (session == this) {
                    activity.level.setProgress(volume);
                    if (focus && !enrolled)
                        activity.micStatus.setText("请目标说话人单独说话约 3 秒");
                    else if (!message.isEmpty()) activity.micStatus.setText(message);
                    else activity.micStatus.setText(decoding ? "正在识别语音…" :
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
            if (focus && !enrolled) {
                if (voiced >= RATE * 3 || end) {
                    if (voiced >= RATE * 2) enroll(Arrays.copyOf(audio, length));
                    length = silence = voiced = 0;
                }
                return;
            }
            if (end || (!decoding && sincePreview >= RATE * 1.25 && voiced >= RATE / 2)) {
                if (voiced >= RATE / 5) decode(Arrays.copyOf(audio, length), end);
                sincePreview = 0;
                if (end) length = silence = voiced = 0;
            }
        }

        void enroll(float[] samples) {
            decoder.execute(() -> {
                if (session != this) return;
                try {
                    enrolled = speaker.enroll(samples);
                    if (enrolled) message = "已锁定说话人 · 请继续说话";
                } catch (RuntimeException error) {
                    fail("声纹识别失败，请关闭指定说话人模式重试");
                }
            });
        }

        void decode(float[] samples, boolean end) {
            if (session != this && finishing != this) return;
            decoding = true;
            if (decoder.isShutdown()) return;
            decoder.execute(() -> {
                if (session != this && finishing != this) return;
                try {
                    if (focus && (!enrolled || !speaker.matches(samples))) {
                        message = "未匹配目标说话人";
                        if (end) activity.ui.post(() -> {
                            if (session == this && activity.active != null)
                                activity.accept(activity.active.source, true);
                        });
                        return;
                    }
                    double energy = 0;
                    for (float sample : samples) energy += sample * sample;
                    double rms = Math.sqrt(energy / samples.length);
                    double gain = Math.min(30, 0.055 / Math.max(rms, 0.0001));
                    if (reduceNoise) {
                        float[] clean = denoiser.enhance(samples);
                        for (int i = 0; i < samples.length; i++)
                            samples[i] += 0.35f * (clean[i] - samples[i]);
                    }
                    for (int i = 0; i < samples.length; i++)
                        samples[i] = (float)Math.max(-1, Math.min(1, samples[i] * gain));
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
