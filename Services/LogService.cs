using XCaliberBlazor.Services;

namespace XCaliberBlazor.Services
{
    public class LogService : ILogService
    {
        public event Action<string, DateTime, byte[], string>? LogAdded;

        public void AddLog(string direction, DateTime time, byte[] data, string decoded)
        {
            // TODO: Implement logging logic
            // This is a basic implementation - you can extend it to write to file, database, etc.
            Console.WriteLine($"[{time:yyyy-MM-dd HH:mm:ss}] {direction}: {decoded}");
            
            // イベントを発火
            LogAdded?.Invoke(direction, time, data, decoded);
        }

        public string DecodePayload(byte[] frame)
        {
            // STX=0x02, ETX=0x03 を除いた部分を表示
            int start = Array.IndexOf(frame, (byte)0x02);
            int end = Array.IndexOf(frame, (byte)0x03);

            if (start >= 0 && end > start && end - start > 1)
            {
                byte[] payload = frame.Skip(start + 1).Take(end - start - 1).ToArray();
                return System.Text.Encoding.ASCII.GetString(payload);  // ASCIIとして解釈
            }
            return "（デコード不能）";
        }
    }
} 