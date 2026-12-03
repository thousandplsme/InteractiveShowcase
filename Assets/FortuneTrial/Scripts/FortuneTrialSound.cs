using UnityEngine;

namespace InteractiveShowcase.FortuneTrial
{
    internal static class FortuneTrialSound
    {
        private const int SampleRate = 22050;

        internal static AudioClip Make(string name, float noteTime, params float[] frequencies)
        {
            int noteSamples = Mathf.RoundToInt(noteTime * SampleRate);
            var samples = new float[noteSamples * frequencies.Length];
            for (int note = 0; note < frequencies.Length; note++)
            {
                for (int i = 0; i < noteSamples; i++)
                {
                    float time = (float)i / SampleRate;
                    float attack = Mathf.Clamp01(time / .008f);
                    float tail = Mathf.Clamp01((noteTime - time) / .03f);
                    float phase = 2f * Mathf.PI * frequencies[note] * time;
                    samples[note * noteSamples + i] = .4f * attack * tail * Mathf.Exp(-12f * time)
                        * (.85f * Mathf.Sin(phase) + .15f * Mathf.Sin(phase * 2f));
                }
            }
            var clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
