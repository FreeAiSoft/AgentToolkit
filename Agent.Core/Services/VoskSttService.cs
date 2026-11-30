using System;
using System.Threading;
using System.Threading.Tasks;
using Agent.Core.Contracts;
using Newtonsoft.Json.Linq;
using Vosk;

namespace Agent.Core.Services
{
    /// <summary>
    /// Offline speech-to-text backed by a local Vosk model. PCM audio (16 kHz, 16-bit, mono)
    /// is fed synchronously into a Vosk recognizer and the returned JSON 'text' field becomes
    /// the transcription. Vosk is CPU-only and runs fully in-process.
    /// </summary>
    public sealed class VoskSttService : ISpeechToTextService
    {
        private readonly Model _model;
        private readonly Action<string> _log;

        public VoskSttService(string modelPath)
            : this(modelPath, null)
        {
        }

        public VoskSttService(string modelPath, Action<string> log)
        {
            if (string.IsNullOrWhiteSpace(modelPath))
                throw new ArgumentException("A Vosk model directory is required.", nameof(modelPath));

            Vosk.Vosk.SetLogLevel(-1);
            _model = new Model(modelPath);
            _log = log;
        }

        public Task<string> TranscribeAsync(byte[] pcmAudio, string language, CancellationToken cancellationToken = default)
        {
            return Task.Run(() => Transcribe(pcmAudio), cancellationToken);
        }

        private string Transcribe(byte[] pcmAudio)
        {
            if (pcmAudio == null || pcmAudio.Length == 0)
            {
                Log("No audio data supplied.");
                return "";
            }

            Log("Transcribing " + pcmAudio.Length + " PCM bytes...");
            try
            {
                using (var recognizer = new VoskRecognizer(_model, 16000.0f))
                {
                    recognizer.AcceptWaveform(pcmAudio, pcmAudio.Length);
                    var json = recognizer.FinalResult();
                    Log("Vosk final result: " + Truncate(json, 1000));

                    var obj = JObject.Parse(json);
                    var text = obj["text"]?.Value<string>()?.Trim();
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        Log("Vosk returned no text.");
                        return "";
                    }

                    return text;
                }
            }
            catch (Exception ex)
            {
                Log("Vosk transcription failed: " + ex);
                throw;
            }
        }

        private void Log(string message)
        {
            try
            {
                _log?.Invoke("[VoskSTT] " + message);
            }
            catch
            {
                // Logging must never break speech recognition.
            }
        }

        private static string Truncate(string s, int max)
        {
            if (s == null) return "";
            return s.Length <= max ? s : s.Substring(0, max);
        }
    }
}
