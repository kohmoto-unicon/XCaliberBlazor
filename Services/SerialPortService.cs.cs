using System.IO.Ports;

namespace XCaliberBlazor.Services
{
    public class SerialPortService : ISerialPortService
    {
        private SerialPort? _serialPort;
        private readonly PumpController _pumpController;
        private Timer? _readTimer;

        public SerialPortService(PumpController pumpController)
        {
            _pumpController = pumpController;
        }

        public List<string> GetAvailablePorts() => SerialPort.GetPortNames().ToList();

        public bool OpenPort(string portName, int baudRate = 9600)
        {
            try
            {
                if (_serialPort?.IsOpen == true)
                {
                    _serialPort.Close();
                }

                _serialPort = new SerialPort(portName, baudRate)
                {
                    Parity = Parity.None,
                    DataBits = 8,
                    StopBits = StopBits.One,
                    ReadTimeout = 5000,
                    WriteTimeout = 5000
                };

                _serialPort.Open();
                
                // データ受信タイマーを開始
                StartReadTimer();
                
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ポートを開けませんでした: {ex.Message}");
                return false;
            }
        }

        public void ClosePort()
        {
            StopReadTimer();
            
            if (_serialPort?.IsOpen == true)
            {
                _serialPort.Close();
                _serialPort.Dispose();
                _serialPort = null;
            }
        }

        public bool IsOpen => _serialPort?.IsOpen == true;

        public SerialPort? GetPort() => _serialPort;

        public bool Write(byte[] data)
        {
            try
            {
                if (_serialPort?.IsOpen == true)
                {
                    _serialPort.Write(data, 0, data.Length);
                    return true;
                }
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"データ送信エラー: {ex.Message}");
                return false;
            }
        }

        public byte[]? Read()
        {
            try
            {
                if (_serialPort?.IsOpen == true && _serialPort.BytesToRead > 0)
                {
                    int length = _serialPort.BytesToRead;
                    byte[] buffer = new byte[length];
                    _serialPort.Read(buffer, 0, length);
                    return buffer;
                }
                return null;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"データ受信エラー: {ex.Message}");
                return null;
            }
        }

        private void StartReadTimer()
        {
            _readTimer?.Dispose();
            _readTimer = new Timer(ReadDataCallback, null, 0, 100); // 100ms間隔でチェック
        }

        private void StopReadTimer()
        {
            _readTimer?.Dispose();
            _readTimer = null;
        }

        private void ReadDataCallback(object? state)
        {
            try
            {
                var data = Read();
                if (data != null && data.Length > 0)
                {
                    _pumpController.ProcessReceivedData(data);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"データ受信コールバックエラー: {ex.Message}");
            }
        }
    }
}
