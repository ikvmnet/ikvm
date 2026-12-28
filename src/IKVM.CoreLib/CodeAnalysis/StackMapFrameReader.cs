using System;
using System.Buffers.Binary;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Reads the bytes of a StackMapTable attribute one after the other, and throws if there are no more.
/// </summary>
ref struct StackMapFrameReader
{

    readonly ReadOnlySpan<byte> _bytes;
    int _position;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="bytes">The content of the attribute.</param>
    public StackMapFrameReader(ReadOnlySpan<byte> bytes)
    {
        _bytes = bytes;
        _position = 0;
    }

    /// <summary>
    /// Gets whether all bytes have been read.
    /// </summary>
    public readonly bool IsAtEnd => _position == _bytes.Length;

    /// <summary>
    /// Reads a byte.
    /// </summary>
    /// <returns></returns>
    /// <exception cref="MalformedAttributeException"></exception>
    public byte ReadByte() => _position < _bytes.Length ? _bytes[_position++] : throw CreateEndException();

    /// <summary>
    /// Reads a number of two bytes.
    /// </summary>
    /// <returns></returns>
    /// <exception cref="MalformedAttributeException"></exception>
    public ushort ReadUInt16()
    {
        if (_bytes.Length - _position < 2)
            throw CreateEndException();

        _position += 2;
        return BinaryPrimitives.ReadUInt16BigEndian(_bytes.Slice(_position - 2));
    }

    /// <summary>
    /// Creates the exception for an attribute that is too short.
    /// </summary>
    /// <returns></returns>
    static MalformedAttributeException CreateEndException() => StackMapTable.CreateFormatException(default, "access beyond the end of attribute");

}
