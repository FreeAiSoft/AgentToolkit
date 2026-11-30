using System;
using System.IO;
using NAudio.Wave;

namespace Agent.Toolkit.Wpf.Controls
{
    /// <summary>
    /// NAudio-based <see cref="IMicrophoneRecorder"/> producing 16 kHz, 16-bit, mono PCM.
    /// Hosts create one instance and pass it to <see cref="ChatControl.AttachServices"/> to
    /// enable the chat microphone button.
    /// </summary>
    public sealed class NaudioMicrophoneRecorder : IMicrophoneRecorder, IDisposable
    {
        private readonly object _sync = new object();
        private readonly int _deviceNumber;
        private WaveInEvent _waveIn;
        private MemoryStream _buffer;

        public NaudioMicrophoneRecorder(int deviceNumber = -1)
        {
            _deviceNumber = deviceNumber;
        }

        public event EventHandler<double> LevelChanged;

        public void Start()
        {
            lock (_sync)
            {
                if (_waveIn != null)
                    throw new InvalidOperationException("Recording is already in progress.");

                var wave = new WaveInEvent
                {
                    DeviceNumber = _deviceNumber,
                    WaveFormat = new WaveFormat(16000, 16, 1),
                    BufferMilliseconds = 100
                };
                wave.DataAvailable += OnDataAvailable;
                wave.RecordingStopped += OnRecordingStopped;

                try
                {
                    wave.StartRecording();
                }
                catch
                {
                    wave.DataAvailable -= OnDataAvailable;
                    wave.RecordingStopped -= OnRecordingStopped;
                    try { wave.Dispose(); } catch { }
                    throw;
                }

                _buffer = new MemoryStream();
                _waveIn = wave;
            }
        }

        public byte[] Stop()
        {
            WaveInEvent wave;
            lock (_sync)
            {
                wave = _waveIn;
                _waveIn = null;
            }

            if (wave == null)
                return Array.Empty<byte>();

            try
            {
                wave.DataAvailable -= OnDataAvailable;
                wave.RecordingStopped -= OnRecordingStopped;
                wave.StopRecording();
            }
            finally
            {
                try { wave.Dispose(); } catch { }
            }

            lock (_sync)
            {
                var result = _buffer == null ? Array.Empty<byte>() : _buffer.ToArray();
                _buffer = null;
                return result;
            }
        }

        public void Dispose()
        {
            try { Stop(); } catch { }
        }

        private void OnDataAvailable(object sender, WaveInEventArgs e)
        {
            lock (_sync)
            {
                if (_buffer != null && e.BytesRecorded > 0)
                    _buffer.Write(e.Buffer, 0, e.BytesRecorded);
            }

            var level = ComputePeak(e.Buffer, e.BytesRecorded);
            LevelChanged?.Invoke(this, level);
        }

        private void OnRecordingStopped(object sender, StoppedEventArgs e)
        {
        }

        private static double ComputePeak(byte[] buffer, int bytesRecorded)
        {
            if (buffer == null || bytesRecorded < 2)
                return 0.0;

            var max = 0;
            for (var i = 0; i + 1 < bytesRecorded; i += 2)
            {
                var sample = (short)(buffer[i] | (buffer[i + 1] << 8));
                var abs = sample < 0 ? -sample : sample;
                if (abs > max) max = abs;
            }

            return Math.Min(1.0, max / 32768.0);
        }
    }
}
