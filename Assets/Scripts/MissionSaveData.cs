using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace MissionSlice
{
    /// <summary>
    /// What the player was doing at the moment of a save. The numbers are written to disk;
    /// never renumber them (add new values at the end and bump the format version instead).
    /// </summary>
    public enum MissionMotionState : byte
    {
        Grounded = 0,
        InCombat = 1,
        OpeningChest = 2, // only in captured quit moments; the state machine has no such state
        Jumping = 3,      // airborne, not falling into a pit
        Falling = 4,      // falling into a pit
    }

    /// <summary>
    /// The whole mission save: the save list decided in CLAUDE.md and nothing else.
    /// The position is the raw one at the moment of the save (it may be mid-air);
    /// MissionResume turns it into the resume position when the save is loaded.
    /// </summary>
    public sealed class MissionSaveRecord
    {
        public string[] LootPickedUp = new string[0];
        public string[] ChestsOpened = new string[0];
        public string[] EnemiesDefeated = new string[0];
        public int Health;
        public Vector3 Position;
        public MissionMotionState MotionState;
        public string MissionZone = "";   // "" when no zone provider is installed
        public bool IsDead;               // phase is saved only when it is Dead
    }

    /// <summary>
    /// Byte layout of the save file, little-endian:
    ///
    ///   0   uint32  format version (CurrentVersion)
    ///   4   int32   total length of the array, header and checksum included
    ///   8   ...     payload
    ///   N-4 uint32  CRC-32 of bytes [0, N-4)
    ///
    /// Payload: int32 health; float32 x, y, z; byte motion state; byte isDead (0 or 1);
    /// string zone; then three id lists (loot, chests, enemies), each a byte count followed
    /// by that many strings. A string is a byte length followed by UTF-8 bytes.
    /// </summary>
    public static class MissionSaveFormat
    {
        public const uint CurrentVersion = 1;

        private const int HeaderSize = 8;
        private const int ChecksumSize = 4;
        private const int MaxIdsPerList = 64;

        public static byte[] Serialize(MissionSaveRecord record)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));

            var bytes = new List<byte>(512);
            WriteUInt32(bytes, CurrentVersion);
            WriteUInt32(bytes, 0); // length, patched below

            WriteUInt32(bytes, unchecked((uint)record.Health));
            WriteSingle(bytes, record.Position.x);
            WriteSingle(bytes, record.Position.y);
            WriteSingle(bytes, record.Position.z);
            bytes.Add((byte)record.MotionState);
            bytes.Add(record.IsDead ? (byte)1 : (byte)0);
            WriteString(bytes, record.MissionZone);
            WriteIdList(bytes, record.LootPickedUp);
            WriteIdList(bytes, record.ChestsOpened);
            WriteIdList(bytes, record.EnemiesDefeated);

            byte[] result = new byte[bytes.Count + ChecksumSize];
            bytes.CopyTo(result);
            PutUInt32(result, 4, (uint)result.Length);
            PutUInt32(result, result.Length - ChecksumSize, Crc32(result, 0, result.Length - ChecksumSize));
            return result;
        }

        /// <summary>Never throws. False (with a reason) for anything that is not a complete, intact save.</summary>
        public static bool TryDeserialize(byte[] bytes, out MissionSaveRecord record, out string problem)
        {
            record = null;

            if (bytes == null || bytes.Length < HeaderSize + ChecksumSize)
            {
                problem = "file is too short to be a save (" + (bytes == null ? 0 : bytes.Length) + " bytes)";
                return false;
            }

            uint version = GetUInt32(bytes, 0);
            if (version != CurrentVersion)
            {
                problem = "unknown format version " + version + " (expected " + CurrentVersion + ")";
                return false;
            }

            uint declaredLength = GetUInt32(bytes, 4);
            if (declaredLength != (uint)bytes.Length)
            {
                problem = "length mismatch: header says " + declaredLength + " bytes, file has " + bytes.Length;
                return false;
            }

            int payloadEnd = bytes.Length - ChecksumSize;
            if (GetUInt32(bytes, payloadEnd) != Crc32(bytes, 0, payloadEnd))
            {
                problem = "checksum mismatch";
                return false;
            }

            try
            {
                var reader = new Reader(bytes, HeaderSize, payloadEnd);
                var parsed = new MissionSaveRecord();
                parsed.Health = unchecked((int)reader.ReadUInt32());
                float x = reader.ReadSingle();
                float y = reader.ReadSingle();
                float z = reader.ReadSingle();
                parsed.Position = new Vector3(x, y, z);
                byte motion = reader.ReadByte();
                byte dead = reader.ReadByte();
                parsed.MissionZone = reader.ReadString();
                parsed.LootPickedUp = reader.ReadIdList();
                parsed.ChestsOpened = reader.ReadIdList();
                parsed.EnemiesDefeated = reader.ReadIdList();

                if (!reader.AtEnd)
                {
                    problem = "unexpected bytes after the record";
                    return false;
                }

                if (motion > (byte)MissionMotionState.Falling || dead > 1)
                {
                    problem = "field out of range (motion state " + motion + ", dead flag " + dead + ")";
                    return false;
                }

                if (IsNotFinite(x) || IsNotFinite(y) || IsNotFinite(z))
                {
                    problem = "position is not a finite number";
                    return false;
                }

                parsed.MotionState = (MissionMotionState)motion;
                parsed.IsDead = dead == 1;
                record = parsed;
                problem = null;
                return true;
            }
            catch (Exception e)
            {
                // Reader throws on a field that runs past the payload; UTF-8 decoding can also throw.
                problem = "record does not parse: " + e.Message;
                return false;
            }
        }

        private static bool IsNotFinite(float value)
        {
            return float.IsNaN(value) || float.IsInfinity(value);
        }

        // ---- writing ----

        private static void WriteUInt32(List<byte> bytes, uint value)
        {
            bytes.Add((byte)value);
            bytes.Add((byte)(value >> 8));
            bytes.Add((byte)(value >> 16));
            bytes.Add((byte)(value >> 24));
        }

        private static void WriteSingle(List<byte> bytes, float value)
        {
            WriteUInt32(bytes, unchecked((uint)BitConverter.SingleToInt32Bits(value)));
        }

        private static void WriteString(List<byte> bytes, string value)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(value ?? "");
            if (utf8.Length > byte.MaxValue)
            {
                throw new ArgumentException("String is too long for the save format: '" + value + "'.");
            }

            bytes.Add((byte)utf8.Length);
            bytes.AddRange(utf8);
        }

        private static void WriteIdList(List<byte> bytes, string[] ids)
        {
            int count = ids == null ? 0 : ids.Length;
            if (count > MaxIdsPerList)
            {
                throw new ArgumentException("Too many ids for the save format: " + count + ".");
            }

            bytes.Add((byte)count);
            for (int i = 0; i < count; i++)
            {
                WriteString(bytes, ids[i]);
            }
        }

        private static void PutUInt32(byte[] bytes, int offset, uint value)
        {
            bytes[offset] = (byte)value;
            bytes[offset + 1] = (byte)(value >> 8);
            bytes[offset + 2] = (byte)(value >> 16);
            bytes[offset + 3] = (byte)(value >> 24);
        }

        private static uint GetUInt32(byte[] bytes, int offset)
        {
            return bytes[offset]
                | ((uint)bytes[offset + 1] << 8)
                | ((uint)bytes[offset + 2] << 16)
                | ((uint)bytes[offset + 3] << 24);
        }

        // ---- reading ----

        private sealed class Reader
        {
            private readonly byte[] bytes;
            private readonly int end;
            private int position;

            public Reader(byte[] bytes, int start, int end)
            {
                this.bytes = bytes;
                this.end = end;
                position = start;
            }

            public bool AtEnd => position == end;

            public byte ReadByte()
            {
                Need(1);
                return bytes[position++];
            }

            public uint ReadUInt32()
            {
                Need(4);
                uint value = GetUInt32(bytes, position);
                position += 4;
                return value;
            }

            public float ReadSingle()
            {
                return BitConverter.Int32BitsToSingle(unchecked((int)ReadUInt32()));
            }

            public string ReadString()
            {
                int length = ReadByte();
                Need(length);
                string value = Encoding.UTF8.GetString(bytes, position, length);
                position += length;
                return value;
            }

            public string[] ReadIdList()
            {
                int count = ReadByte();
                if (count > MaxIdsPerList)
                {
                    throw new FormatException("id list has " + count + " entries");
                }

                var ids = new string[count];
                for (int i = 0; i < count; i++)
                {
                    ids[i] = ReadString();
                }

                return ids;
            }

            private void Need(int count)
            {
                if (position + count > end)
                {
                    throw new FormatException("field runs past the end of the record");
                }
            }
        }

        // ---- CRC-32 (IEEE 802.3, the zlib/PNG polynomial) ----

        private static readonly uint[] CrcTable = BuildCrcTable();

        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                }

                table[n] = c;
            }

            return table;
        }

        public static uint Crc32(byte[] bytes, int offset, int count)
        {
            uint crc = 0xFFFFFFFFu;
            for (int i = offset; i < offset + count; i++)
            {
                crc = CrcTable[(crc ^ bytes[i]) & 0xFF] ^ (crc >> 8);
            }

            return crc ^ 0xFFFFFFFFu;
        }
    }
}
