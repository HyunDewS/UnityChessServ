using UnityChessServ.Util;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace UnityChessServ.Network
{
    class PacketUtil
    {
        public byte[] PacketData;
        public int Index;

        /// <summary>
        /// 송신할 패킷을 담을 클래스를 헤더와 함께 선언함
        /// </summary>
        public PacketUtil(SendHandler header = SendHandler.Null)
        {
            this.PacketData = new byte[ServerSocket.PACKET_MAX_SIZE];
            this.Index = 0;

            // 헤더(4바이트 정수)를 가장 먼저 기록
            SetInt((int)header);
        }

        /// <summary>
        /// 수신받을 패킷을 담기 위한 클래스를 선언함
        /// </summary>
        public PacketUtil(byte[] byteCode)
        {
            this.PacketData = byteCode;
            this.Index = 0;
        }

        #region Set Methods (데이터 쓰기)

        public void SetByte(byte value)
        {
            if (Index < PacketData.Length)
            {
                PacketData[Index++] = value;
            }
            else
            {
                throw new IndexOutOfRangeException("서버 패킷 버퍼 크기를 초과했습니다.");
            }
        }

        public void SetBool(bool value)
        {
            SetByte((byte)(value ? 1 : 0));
        }

        public void SetShort(short value)
        {
            byte[] temp = BitConverter.GetBytes(value);
            Array.Copy(temp, 0, PacketData, Index, 2);
            Index += 2;
        }

        public void SetInt(int value)
        {
            byte[] temp = BitConverter.GetBytes(value);
            Array.Copy(temp, 0, PacketData, Index, 4);
            Index += 4;
        }

        public void SetFloat(float value)
        {
            byte[] temp = BitConverter.GetBytes(value);
            Array.Copy(temp, 0, PacketData, Index, 4);
            Index += 4;
        }

        public void SetDouble(double value)
        {
            byte[] temp = BitConverter.GetBytes(value);
            Array.Copy(temp, 0, PacketData, Index, 8);
            Index += 8;
        }

        public void SetString(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                SetInt(0);
                return;
            }
            byte[] byteCode = Encoding.UTF8.GetBytes(value);
            // 클라이언트와 동일하게 문자열 길이를 int(4바이트)로 기록
            SetInt(byteCode.Length);
            Array.Copy(byteCode, 0, PacketData, Index, byteCode.Length);
            Index += byteCode.Length;
        }

        public void SetBytes(byte[] value)
        {
            Array.Copy(value, 0, PacketData, Index, value.Length);
            Index += value.Length;
        }

        #endregion

        #region Get Methods (데이터 읽기)

        public bool IsReadable()
        {
            return PacketData != null && Index < PacketData.Length;
        }

        public byte GetByte()
        {
            if (IsReadable())
            {
                return PacketData[Index++];
            }
            Console.WriteLine("[Error] PacketData Read Overflow (GetByte)");
            return 0;
        }

        public bool GetBool()
        {
            return GetByte() != 0;
        }

        public short GetShort()
        {
            if (Index + 2 > PacketData.Length) return 0;
            short value = BitConverter.ToInt16(PacketData, Index);
            Index += 2;
            return value;
        }

        public int GetInt()
        {
            if (Index + 4 > PacketData.Length) return 0;
            int value = BitConverter.ToInt32(PacketData, Index);
            Index += 4;
            return value;
        }

        public float GetFloat()
        {
            if (Index + 4 > PacketData.Length) return 0;
            float value = BitConverter.ToSingle(PacketData, Index);
            Index += 4;
            return value;
        }

        public double GetDouble()
        {
            if (Index + 8 > PacketData.Length) return 0;
            double value = BitConverter.ToDouble(PacketData, Index);
            Index += 8;
            return value;
        }

        public string GetString()
        {
            // 문자열 길이를 int로 읽음
            int size = GetInt();
            if (size <= 0 || Index + size > PacketData.Length) return string.Empty;

            string str = Encoding.UTF8.GetString(PacketData, Index, size);
            Index += size;
            return str;
        }

        #endregion

        /// <summary>
        /// 패킷 송신 시 맨 앞에 4바이트 전체 길이를 추가하여 전송용 배열 리턴
        /// </summary>
        public byte[] GetSendData()
        {
            int totalSize = Index + 4;
            byte[] totalData = new byte[totalSize];

            byte[] packetLen = BitConverter.GetBytes(totalSize);

            Array.Copy(packetLen, 0, totalData, 0, 4);
            Array.Copy(PacketData, 0, totalData, 4, Index);

            return totalData;
        }

        public byte[] GetBytes()
        {
            return PacketData;
        }

        public string PrintPacket()
        {
            var sb = new StringBuilder("Packet Data: ");
            for (var i = 0; i < Index; i++)
            {
                sb.Append(PacketData[i].ToString("X2") + " ");
            }
            return sb.ToString();
        }
    }
}