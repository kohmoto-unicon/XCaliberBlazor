
using System.IO.Ports;

namespace XCaliberBlazor.Services
{
    public interface ISerialPortService
    {
        List<string> GetAvailablePorts();
        bool OpenPort(string portName, int baudRate = 9600);
        void ClosePort();
        bool IsOpen { get; }
        SerialPort? GetPort();
        bool Write(byte[] data);
        byte[]? Read();
        void SetPumpController(PumpController pumpController);
    }
}
