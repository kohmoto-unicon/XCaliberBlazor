using System.IO.Ports;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;

namespace XCaliberBlazor.Services
{
    public class PumpController
    {
        private readonly ISerialPortService _serialPortService;
        private readonly ILogService _logService;
        private TaskCompletionSource<byte[]>? tcs;
        private readonly object lockObj = new();
        private readonly List<byte> receiveBuffer = [];

        public int PumpNumber { get; set; } = 0;
        public int Address { get; set; } = 0;
        public PumpStatus Status { get; set; } = 0;
        public int LoopCount { get; set; } = 0;
        public int Position { get; set; } = 0;
        public int InitialSpeed { get; set; } = 900;
        public int Gradient { get; set; } = 7;
        public int MaxSpeed { get; set; } = 1400;
        public int MoveValue1 { get; set; } = 1000;
        public int MoveValue2 { get; set; } = -1000;

        public string Payload { get; set; } = "";
        public Func<string, Task> DebugLogCallback = text => Task.CompletedTask;
        public static bool DT_Mode { get; set; } = false;

        public enum PumpStatus
        {
            Stop = 0,
            Busy,
            Error,
        }

        public PumpController(ISerialPortService serialPortService, ILogService logService)
        {
            _serialPortService = serialPortService;
            _logService = logService;
        }

        public void Initialize()
        {
            Position = 0;
            Status = PumpStatus.Stop;
        }

        public void SetInitialPosition(int position)
        {
            Position = position;
        }

        public void SetInitialSpeed(int speed)
        {
            InitialSpeed = speed;
        }

        public void SetGradient(int gradient)
        {   //勾配セット
            Gradient = gradient;
        }

        public void SetMaxSpeed(int speed)
        {
            MaxSpeed = speed;
        }

        public void MoveToAbsolutePosition(int targetPosition)
        {
            Position = targetPosition;
            Status = PumpStatus.Busy;
        }

        public void MoveRelative(int offset)
        {
            Position += offset;
            Status = PumpStatus.Busy;
        }

        public void SingleMove1(int movevalue1)
        {
            MoveRelative(movevalue1);
        }

        public void SingleMove2(int movevalue2)
        {
            MoveRelative(movevalue2);
        }

        public void RepeatOperation()
        {
            for (int i = 0; i < LoopCount; i++)
            {
                Console.WriteLine($" ループ {i + 1} / {LoopCount}");
                SingleMove1(1);
                SingleMove2(2);
            }
            Status = 0;
        }

        public int RequestResponse()
        {
            return 0;
        }

        public void EmergencyStop()
        {
            Status = PumpStatus.Error;
            // 必要なら移動中の停止やエラーコマンド送信を追加
        }

        public async Task<bool> SendCommandAsync(string command, byte address, CancellationToken token, bool expectsResponse)
        {
            try
            {
                if (!_serialPortService.IsOpen)
                    return false;

                Payload = string.Empty;

                byte[] sendData = CreateFullCommand(address, command);
                if (DebugLogCallback != null)
                    await DebugLogCallback($"送信: {string.Join(", ", sendData.Select(b => $"0x{b:X2}"))}");

                if (!expectsResponse)
                {
                    // 実際のシリアル通信で送信
                    bool writeSuccess = _serialPortService.Write(sendData);
                    _logService?.AddLog("送信", DateTime.Now, sendData, command);
                    return writeSuccess;
                }

                // 応答待ちが必要な場合は tcs をセット
                lock (lockObj)
                {
                    tcs = new TaskCompletionSource<byte[]>();
                }

                // 実際のシリアル通信で送信
                bool writeSuccess2 = _serialPortService.Write(sendData);
                if (!writeSuccess2)
                {
                    lock (lockObj)
                    {
                        tcs?.TrySetCanceled();
                    }
                    return false;
                }

                _logService?.AddLog("送信", DateTime.Now, sendData, command);

                using (token.Register(() =>
                {
                    lock (lockObj)
                    {
                        tcs?.TrySetCanceled();
                    }
                }))
                {
                    // 応答を待機
                    byte[] response = await tcs.Task;
                    Payload = ExtractPayload(response);
                    return true;
                }
            }
            catch (TaskCanceledException)
            {
                Debug.WriteLine("応答なし（タイムアウト）：正常な応答なし");
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"コマンドエラー: {ex.Message}");
                return false;
            }
            finally
            {
                lock (lockObj)
                {
                    tcs = null;  // tcsをクリア（次の送信用）
                }
            }
        }

        public static bool IsValidResponse(byte[] data)
        {
            if (data == null || data.Length == 0)
                return false;

            // 通常応答（STX?ETX+CHK形式）
            if (data.Length < 4 || data[0] != 0x02 || !data.Contains((byte)0x03))
                return false;

            int etxIndex = Array.LastIndexOf(data, 0x03);
            if (etxIndex < 2 || etxIndex + 1 >= data.Length)
                return false;

            byte checksum = 0x00;
            for (int i = 0; i <= etxIndex; i++)
                checksum ^= data[i];

            byte receivedChecksum = data[etxIndex + 1];
            bool isValid = checksum == receivedChecksum;

            return isValid;
        }

        private string ExtractPayload(byte[] data)
        {
            int stxIndex = Array.IndexOf(data, (byte)0x02);
            int etxIndex = Array.IndexOf(data, (byte)0x03);

            if (stxIndex == -1 || etxIndex == -1 || etxIndex <= stxIndex)
                return string.Empty;

            return Encoding.ASCII.GetString(data, stxIndex + 1, etxIndex - stxIndex - 1);
        }

        public static byte[] CreateFullCommand(byte address, string cmd)
        {
            //STXとポンプアドレスとシーケンスNoとETXとCSを追加する。
            const byte STX = 0x02;
            const byte ETX = 0x03;
            int length;
            // コマンド文字列をASCIIバイト配列に変換
            byte[] cmdBytes = Encoding.ASCII.GetBytes(cmd);

            DT_Mode = false;

            if (DT_Mode)
            {
                length = 1 + 1 + 1 + cmdBytes.Length;
            }
            else
            {
                // 全体の長さ：STX(1) + ポンプアドレス(1) + シーケンスNo(1) + cmdBytes + ETX(1) + チェックサム(1)
                length = 1 + 1 + 1 + cmdBytes.Length + 1 + 1;
            }

            byte[] buffer = new byte[length];

            int index = 0;

            if (DT_Mode)
            {
                buffer[index++] = 0x2F;      // '/'

                buffer[index++] = address;  // アドレス

                // コマンドをコピー
                Array.Copy(cmdBytes, 0, buffer, index, cmdBytes.Length);
                index += cmdBytes.Length;

                buffer[index++] = 0x0D;      // CR
            }
            else
            {
                if (cmd == "Q")
                {
                    // Qコマンドは特殊パターン（STX + ADDR + SEQ + 'Q'+ 'R' + ETX + CHK）
                    byte[] qbuffer = new byte[7];
                    qbuffer[0] = STX;
                    qbuffer[1] = address;
                    qbuffer[2] = 0x31;
                    qbuffer[3] = (byte)'Q';
                    qbuffer[4] = (byte)'R';
                    qbuffer[5] = ETX;
                    qbuffer[6] = (byte)(qbuffer[0] ^ qbuffer[1] ^ qbuffer[2] ^ qbuffer[3] ^ qbuffer[4] ^ qbuffer[5]);
                    return qbuffer;
                }

                buffer[index++] = STX;      // STX

                buffer[index++] = address;  // アドレス

                buffer[index++] = 0x31;  // シーケンスNo（31h固定）

                // コマンドをコピー
                Array.Copy(cmdBytes, 0, buffer, index, cmdBytes.Length);
                index += cmdBytes.Length;

                buffer[index++] = ETX;      // ETX

                // チェックサム計算（STXからETXまでXORで1バイトに）
                byte sum = 0x00;
                for (int i = 0; i < (index); i++)  // indexはETXの位置なので範囲内
                {
                    sum ^= buffer[i];
                }

                buffer[index] = sum;   // チェックサム
            }

            return buffer;
        }

        public void ProcessReceivedData(byte[] data)
        {
            if (data == null || data.Length == 0) return;

            lock (receiveBuffer)
            {
                receiveBuffer.AddRange(data);
                ProcessReceiveBuffer();
            }
        }

        private void ProcessReceiveBuffer()
        {
            while (true)
            {
                int start = receiveBuffer.IndexOf(0x02);  // STX
                if (start < 0)
                {
                    receiveBuffer.Clear();  // STX がない場合はクリア
                    return;
                }

                // 最小バッファサイズ = STX + ETX + チェックサムを含むと仮定
                if (receiveBuffer.Count < start + 4) return;

                int etxIndex = receiveBuffer.IndexOf(0x03, start + 1);  // ETX
                if (etxIndex < 0 || etxIndex + 1 >= receiveBuffer.Count) return;  // ETXないか、チェックサム足りない

                // フレームを抽出
                int frameLength = etxIndex - start + 2; // ETXまで + チェックサム1バイト
                byte[] frame = receiveBuffer.Skip(start).Take(frameLength).ToArray();

                // チェックサム確認
                if (!IsValidChecksum(frame))
                {
                    receiveBuffer.RemoveRange(0, etxIndex + 2);  // クリア
                    continue;
                }

                // 受信フレーム ログ + Payload 更新 + tcs設定
                string log = string.Join(", ", frame.Select(b => $"0x{b:X2}"));
                _ = DebugLogCallback?.Invoke($"受信: {log}");

                Payload = ExtractPayload(frame);
                _logService.AddLog("受信", DateTime.Now, frame, _logService.DecodePayload(frame));

                lock (lockObj)
                {
                    if (tcs != null && !tcs.Task.IsCompleted && IsValidResponse(frame))
                    {
                        tcs.TrySetResult(frame);
                    }
                }

                // フレームをバッファから削除して次へ
                receiveBuffer.RemoveRange(0, start + frameLength);
            }
        }

        private bool IsValidChecksum(byte[] frame)
        {
            if (frame.Length < 4) return false;

            // チェックサム計算：STX～ETX（含む）
            byte xor = 0x00;
            for (int i = 0; i < frame.Length - 1; i++)  // 最後1バイトはチェックサム除く
            {
                xor ^= frame[i];
            }

            byte expectedChecksum = frame[frame.Length - 1];  // 最後のバイトがチェックサム
            return xor == expectedChecksum;
        }
    }
}
