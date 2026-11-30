using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using WsjtxUtils.WsjtxMessages.Messages;

namespace WsjtxUtils.WsjtxMessages
{
    /// <summary>
    /// Reads WSJT-X messages from a memory source
    /// </summary>
    public class WsjtxMessageReader : WsjtxBaseReaderWriter
    {
        /// <summary>
        /// Constructs a WSJT-X message reader from the specified memory source
        /// </summary>
        /// <param name="source">The datagram bytes.</param>
        /// <exception cref="ArgumentException">The header is too short or has an invalid magic number.</exception>
        public WsjtxMessageReader(Memory<byte> source) : base(source)
        {
            if (source.Length < WsjtxConstants.HeaderLengthInBytes)
                throw new ArgumentException(
                    $"Expecting greater than {WsjtxConstants.HeaderLengthInBytes} bytes for a valid message, {buffer.Length} found.");

            if (!StartsWithMagicNumber(source.Span))
                throw new ArgumentException($"Expecting magic number 0xadbccbda, not found.");
        }

        /// <summary>
        /// Checks the datagram’s leading magic number.
        /// </summary>
        /// <param name="data">The datagram bytes. At least four bytes must be available.</param>
        /// <returns>Whether the first four bytes match the WSJT-X magic number.</returns>
        private static bool StartsWithMagicNumber(ReadOnlySpan<byte> data)
        {
            return BinaryPrimitives.ReadUInt32BigEndian(data) == WsjtxConstants.MagicNumber;
        }

        /// <summary>
        /// Checks whether bytes remain unread.
        /// </summary>
        /// <returns>Whether the buffer contains bytes after the current position.</returns>
        public bool IsDataAvailable()
        {
            return Position < BufferLength;
        }

        /// <summary>
        /// Reads the message type from the header and restores the reader position.
        /// </summary>
        /// <returns>The message type from the datagram header.</returns>
        public MessageType PeekMessageType()
        {
            var originalPosition = Position;
            Position = WsjtxConstants.MessageTypePosition;

            var messageType = ReadMessageType();

            Position = originalPosition;

            return messageType;
        }

        /// <summary>
        /// Reads a single byte.
        /// </summary>
        /// <returns>The byte at the current position.</returns>
        public byte ReadByte()
        {
            return buffer.Span[Position++];
        }

        /// <summary>
        /// Reads a Boolean value encoded as one byte.
        /// </summary>
        /// <returns>Whether the encoded byte equals the protocol’s true value.</returns>
        public bool ReadBool()
        {
            return buffer.Span[Position++] == WsjtxConstants.TrueValue;
        }

        /// <summary>
        /// Reads a signed 16-bit integer in big-endian order.
        /// </summary>
        public short ReadInt16()
        {
            short result = BinaryPrimitives.ReadInt16BigEndian(buffer.Span.Slice(Position, 2));
            Position += WsjtxConstants.SizeOfShort;
            return result;
        }

        /// <summary>
        /// Reads an unsigned 16-bit integer in big-endian order.
        /// </summary>
        public ushort ReadUInt16()
        {
            ushort result = BinaryPrimitives.ReadUInt16BigEndian(buffer.Span.Slice(Position, 2));
            Position += WsjtxConstants.SizeOfShort;
            return result;
        }

        /// <summary>
        /// Reads a signed 32-bit integer in big-endian order.
        /// </summary>
        /// <returns>The decoded signed 32-bit integer.</returns>
        public int ReadInt32()
        {
            int result = BinaryPrimitives.ReadInt32BigEndian(buffer.Span.Slice(Position, 4));
            Position += WsjtxConstants.SizeOfInt;
            return result;
        }

        /// <summary>
        /// Reads an unsigned 32-bit integer in big-endian order.
        /// </summary>
        public uint ReadUInt32()
        {
            uint result = BinaryPrimitives.ReadUInt32BigEndian(buffer.Span.Slice(Position, 4));
            Position += WsjtxConstants.SizeOfInt;
            return result;
        }

        /// <summary>
        /// Reads a signed 64-bit integer in big-endian order.
        /// </summary>
        /// <returns>The decoded signed 64-bit integer.</returns>
        public long ReadInt64()
        {
            long result = BinaryPrimitives.ReadInt64BigEndian(buffer.Span.Slice(Position, 8));
            Position += WsjtxConstants.SizeOfLong;
            return result;
        }

        /// <summary>
        /// Reads an unsigned 64-bit integer in big-endian order.
        /// </summary>
        public ulong ReadUInt64()
        {
            ulong result = BinaryPrimitives.ReadUInt64BigEndian(buffer.Span.Slice(Position, 8));
            Position += WsjtxConstants.SizeOfLong;
            return result;
        }

        /// <summary>
        /// Reads a double-precision value in big-endian order.
        /// </summary>
        /// <returns>The decoded IEEE 754 double-precision value.</returns>
        public double ReadDouble()
        {
            return BitConverter.Int64BitsToDouble(ReadInt64());
        }

        /// <summary>
        /// Reads a length-prefixed UTF-8 string.
        /// </summary>
        /// <remarks>An empty or null wire value is returned as <see cref="string.Empty"/>.</remarks>
        /// <exception cref="InsufficientMemoryException">The string extends past the datagram or its backing memory is unavailable as an array.</exception>
        /// <returns>The decoded UTF-8 string.</returns>
        public string ReadString()
        {
            uint size = ReadUInt32();
            if (size == 0 || size == uint.MaxValue)
                return string.Empty;

            if (size > buffer.Length - Position)
                throw new InsufficientMemoryException("The string extends past the end of the datagram.");

            var length = (int)size;
            if (MemoryMarshal.TryGetArray(buffer.Slice(Position, length), out ArraySegment<byte> segment) &&
                segment.Array != null)
            {
                Position += length;
                return Encoding.UTF8.GetString(segment.Array!, segment.Offset, length);
            }

            throw new InsufficientMemoryException("Unable to allocate the array from the buffer.");
        }

        /// <summary>
        /// Reads the wire schema version.
        /// </summary>
        /// <returns>The encoded schema version.</returns>
        public SchemaVersion ReadSchemaVersion()
        {
            return (SchemaVersion)ReadUInt32();
        }

        /// <summary>
        /// Reads the encoded message type.
        /// </summary>
        /// <returns>The encoded message type.</returns>
        public MessageType ReadMessageType()
        {
            return (MessageType)ReadUInt32();
        }

        /// <summary>
        /// Reads the one-byte special operation mode.
        /// </summary>
        /// <returns>The encoded special operation mode.</returns>
        public SpecialOperationMode ReadSpecialOperationMode()
        {
            return (SpecialOperationMode)ReadByte();
        }

        /// <summary>
        /// Reads an enumeration with a byte or unsigned 32-bit underlying type.
        /// </summary>
        /// <typeparam name="T">Type of enumeration</typeparam>
        /// <exception cref="NotImplementedException">Exception thrown if the underlying type is not implemented</exception>
        /// <returns>The enumeration value represented by the encoded integer.</returns>
        public T ReadEnum<T>() where T : Enum
        {
            var enumType = typeof(T);
            var underlyingType = Enum.GetUnderlyingType(enumType);
            var typeCode = Type.GetTypeCode(underlyingType);

            object value = typeCode switch
            {
                TypeCode.UInt32 => ReadUInt32(),
                TypeCode.Byte => ReadByte(),
                _ => throw new NotImplementedException(
                    $"Enum {enumType.Name} has a type of {underlyingType.Name} which is not implemented")
            };

            return (T)Enum.ToObject(enumType, value);
        }

        /// <summary>
        /// Reads a Qt date encoded as a Julian day number.
        /// </summary>
        /// <returns>The calendar date at midnight.</returns>
        public DateTime ReadQDate()
        {
            // Dates are stored internally as a Julian Day number, an integer count of every day in a contiguous range,
            // with 24 November 4714 BCE in the Gregorian calendar
            return DateTime.FromOADate(ReadInt64() - WsjtxConstants.JulianConstant).Date;
        }

        /// <summary>
        /// Reads the Qt date, time, and time-specifier fields.
        /// </summary>
        /// <exception cref="NotImplementedException">Exception thrown if the <see cref="Timespec"/> is <see cref="Timespec.TimeZone"/> or unknown</exception>
        /// <returns>The decoded timestamp with the corresponding <see cref="DateTimeKind"/>.</returns>
        public DateTime ReadQDateTime()
        {
            var result = ReadQDate();
            result = result.AddMilliseconds(ReadUInt32());
            var timespec = (Timespec)ReadByte();

            DateTimeKind kind;
            switch (timespec)
            {
                case Timespec.Local:
                    kind = DateTimeKind.Local;
                    break;
                case Timespec.UTC:
                    kind = DateTimeKind.Utc;
                    break;
                case Timespec.OffsetFromUTCSeconds:
                    result = result.AddSeconds(ReadInt32());
                    kind = DateTimeKind.Utc;
                    break;
                default:
                    throw new NotImplementedException($"Timespec {timespec} is not implemented.");
            }

            return DateTime.SpecifyKind(result, kind);
        }
    }
}