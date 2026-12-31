package local.live.translate;

import android.content.res.AssetManager;
import com.k2fsa.sherpa.onnx.OnlineStream;
import com.k2fsa.sherpa.onnx.SpeakerEmbeddingExtractor;
import com.k2fsa.sherpa.onnx.SpeakerEmbeddingExtractorConfig;

final class Speaker {
    private final SpeakerEmbeddingExtractor extractor;
    private float[] reference;

    Speaker(AssetManager assets) {
        extractor = new SpeakerEmbeddingExtractor(assets,
            new SpeakerEmbeddingExtractorConfig("speaker.onnx", 2, false, "cpu"));
    }

    boolean enroll(float[] samples) {
        reference = embedding(samples);
        return reference != null;
    }

    boolean matches(float[] samples) {
        if (reference == null || samples.length < 16000) return false;
        float[] candidate = embedding(samples);
        if (candidate == null) return false;
        double similarity = 0;
        for (int i = 0; i < reference.length; i++) similarity += reference[i]*candidate[i];
        return similarity >= 0.38;
    }

    private float[] embedding(float[] samples) {
        OnlineStream stream = extractor.createStream();
        try {
            stream.acceptWaveform(samples, 16000);
            stream.inputFinished();
            if (!extractor.isReady(stream)) return null;
            float[] vector = extractor.compute(stream);
            double norm = 0;
            for (float x : vector) norm += x*x;
            if (!(norm > 0)) return null;
            norm = Math.sqrt(norm);
            for (int i = 0; i < vector.length; i++) vector[i] /= norm;
            return vector;
        } finally {
            stream.release();
        }
    }

    void release() {
        extractor.release();
        reference = null;
    }
}
