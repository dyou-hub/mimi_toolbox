package local.live.translate;

import java.io.DataInputStream;
import java.io.IOException;
import java.io.InputStream;
import java.util.Arrays;

/** 32-band speech mask, with 50% overlap and a sine analysis/synthesis window. */
final class Denoiser {
    private static final int SIZE = 512;
    private static final int HOP = SIZE / 2;
    private final float[] first, bias, second, outputBias;
    private final double[] real = new double[SIZE], imag = new double[SIZE];
    private final double[] window = new double[SIZE];
    private final int[] bands = new int[HOP + 1], sizes = new int[32];
    private final float[] features = new float[64], hidden = new float[64];
    private final double[] gains = new double[32], power = new double[32];

    Denoiser(InputStream input) throws IOException {
        try (DataInputStream data = new DataInputStream(input)) {
            first = read(data, 64 * 64);
            bias = read(data, 64);
            second = read(data, 64 * 32);
            outputBias = read(data, 32);
        }
        for (int i = 0; i < SIZE; i++) window[i] = Math.sin(Math.PI * i / SIZE);
        int band = 0;
        for (int i = 0; i <= HOP; i++) {
            while (band < 31 && i >= Math.max(band + 1, Math.round((band + 1) * (band + 1) / 4f)))
                band++;
            bands[i] = band;
            sizes[band]++;
        }
    }

    private static float[] read(DataInputStream data, int count) throws IOException {
        float[] result = new float[count];
        for (int i = 0; i < count; i++) result[i] = data.readFloat();
        return result;
    }

    private void transform(boolean inverse) {
        for (int i = 0; i < SIZE; i++) {
            int j = Integer.reverse(i) >>> 23;
            if (j > i) {
                double tmp = real[i]; real[i] = real[j]; real[j] = tmp;
                tmp = imag[i]; imag[i] = imag[j]; imag[j] = tmp;
            }
        }
        for (int n = 2; n <= SIZE; n *= 2) {
            double angle = (inverse ? 2 : -2) * Math.PI / n;
            double cosine = Math.cos(angle), sine = Math.sin(angle);
            for (int start = 0; start < SIZE; start += n) {
                double wr = 1, wi = 0;
                for (int i = start; i < start + n / 2; i++) {
                    int j = i + n / 2;
                    double r = real[j]*wr - imag[j]*wi;
                    double t = real[j]*wi + imag[j]*wr;
                    real[j] = real[i]-r; imag[j] = imag[i]-t;
                    real[i] += r; imag[i] += t;
                    double next = wr*cosine - wi*sine;
                    wi = wr*sine + wi*cosine;
                    wr = next;
                }
            }
        }
    }

    private void predict(boolean initial) {
        Arrays.fill(power, 0);
        for (int i = 0; i <= HOP; i++)
            power[bands[i]] += real[i]*real[i] + imag[i]*imag[i];
        double mean = 0;
        for (int i = 0; i < 32; i++) {
            power[i] = Math.log(power[i]/sizes[i] + 1e-9);
            mean += power[i]/32;
        }
        for (int i = 0; i < 32; i++) {
            float centered = (float)((power[i]-mean)/5);
            features[i+32] = initial ? 0 : Math.max(-2, Math.min(2, centered-features[i]));
            features[i] = Math.max(-2, Math.min(2, centered));
        }
        System.arraycopy(bias,0,hidden,0,64);
        for (int i = 0; i < 64; i++)
            for (int j = 0; j < 64; j++) hidden[j] += features[i]*first[i*64+j];
        for (int i = 0; i < 32; i++) {
            double value = outputBias[i];
            for (int j = 0; j < 64; j++) value += Math.max(0,hidden[j])*second[j*32+i];
            double mask = 1/(1+Math.exp(-value));
            gains[i] = 0.15 + 0.85 * mask;
        }
    }

    float[] enhance(float[] samples) {
        float[] result = new float[samples.length];
        for (int start = -HOP; start < samples.length; start += HOP) {
            for (int i = 0; i < SIZE; i++) {
                int index = start+i;
                real[i] = index >= 0 && index < samples.length ? samples[index]*window[i] : 0;
                imag[i] = 0;
            }
            transform(false);
            predict(start == -HOP);
            for (int i = 0; i < SIZE; i++) {
                double gain = gains[bands[Math.min(i, SIZE-i)]];
                real[i] *= gain;
                imag[i] *= gain;
            }
            transform(true);
            for (int i = 0; i < SIZE; i++) {
                int index = start+i;
                if (index >= 0 && index < samples.length) result[index] += real[i]*window[i]/SIZE;
            }
        }
        return result;
    }
}
