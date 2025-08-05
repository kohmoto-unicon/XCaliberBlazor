
namespace XCaliberBlazor.Services
{
    public interface ILogService
    {
        void AddLog(string direction, DateTime time, byte[] data, string decoded);
        string DecodePayload(byte[] frame);
        event Action<string, DateTime, byte[], string>? LogAdded;
    }
}
