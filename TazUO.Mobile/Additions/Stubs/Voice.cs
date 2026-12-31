// MobileUO: voice recognition needs a native library that isn't part of the app yet.
// TazUO's voice manager catches this and logs it.

using System;

namespace Vosk
{
    public static class Vosk
    {
        public static void SetLogLevel(int level) { }
    }

    public sealed class Model : IDisposable
    {
        public Model(string path) => throw new NotSupportedException("Voice recognition isn't available on mobile.");
        public void Dispose() { }
    }

    public sealed class VoskRecognizer : IDisposable
    {
        public VoskRecognizer(Model model, float sampleRate) { }
        public bool AcceptWaveform(byte[] data, int length) => false;
        public string Result() => "{}";
        public string PartialResult() => "{}";
        public string FinalResult() => "{}";
        public void Reset() { }
        public void Dispose() { }
    }
}
