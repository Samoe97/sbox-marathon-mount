/*
Oodle Kraken decompressor, ported to safe C# for the Marathon s&box mount.

Port of the Kraken path of "ooz" (https://github.com/powzix/ooz, kraken.cpp):
  === Kraken Decompressor for Windows ===
  Copyright (C) 2016, Powzix

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program.  If not, see <http://www.gnu.org/licenses/>.

Port notes: the s&box sandbox has no unsafe code, so every pointer in the original is an
int index into one working array (input, output and scratch live side by side in it, which
keeps the original's "does this pointer point at scratch" logic intact). The 8/16 byte
block copies of the original are replaced by exact-length forward copies. Only decoder
type 6 (Kraken) is supported.
*/

using System;
using System.Collections.Generic;
using System.Numerics;

namespace Marathon.Tiger;

/// <summary>One decompressor per thread that needs one: each keeps large working tables.</summary>
public sealed class KrakenPool : IBlockDecompressor
{
	readonly Stack<KrakenDecompressor> _idle = new();

	public int Decompress( ReadOnlySpan<byte> input, Span<byte> output )
	{
		KrakenDecompressor kraken;
		lock ( _idle ) if ( !_idle.TryPop( out kraken ) ) kraken = new();
		try { return kraken.Decompress( input, output ); }
		finally { lock ( _idle ) _idle.Push( kraken ); }
	}
}

public sealed class KrakenDecompressor : IBlockDecompressor
{
	const int Pad = 64;
	const int ScratchSize = 0x6C000;
	const int LzTableHeader = 64;

	readonly object _lock = new();

	byte[] M = Array.Empty<byte>();
	int _srcBase, _dstBase, _scratchBase, _scratchEnd;

	// Stage-2 tables (int* in the original); kept apart from M.
	readonly int[] _offs = new int[0x20000 + 16];
	readonly int[] _lens = new int[0x20000 + 16];
	int _offsSize, _lensSize;
	int _litStream, _litStreamSize, _cmdStream, _cmdStreamSize;

	public int Decompress( ReadOnlySpan<byte> input, Span<byte> output )
	{
		lock ( _lock )
		{
			Layout( input.Length, output.Length );
			input.CopyTo( M.AsSpan( _srcBase ) );

			int n = DecompressCore( _srcBase, input.Length, _dstBase, output.Length );
			if ( n <= 0 ) return n;
			M.AsSpan( _dstBase, n ).CopyTo( output );
			return n;
		}
	}

	void Layout( int srcLen, int dstLen )
	{
		_srcBase = Pad;
		_dstBase = _srcBase + srcLen + Pad;
		_scratchBase = _dstBase + dstLen + Pad;
		_scratchEnd = _scratchBase + ScratchSize;
		int total = _scratchEnd + Pad;
		if ( M.Length < total ) M = new byte[total + 0x10000];
	}

	// ---------------------------------------------------------------- top level

	int DecompressCore( int src, int srcLen, int dst, int dstLen )
	{
		var hdr = new Header();
		int offset = 0;
		while ( dstLen != 0 )
		{
			if ( !DecodeStep( ref hdr, dst, offset, dstLen, src, srcLen, out int srcUsed, out int dstUsed ) ) return -1;
			if ( srcUsed == 0 ) return -1;
			src += srcUsed;
			srcLen -= srcUsed;
			dstLen -= dstUsed;
			offset += dstUsed;
		}
		return srcLen != 0 ? -1 : offset;
	}

	struct Header
	{
		public int DecoderType;
		public bool Uncompressed;
		public bool UseChecksums;
	}

	bool DecodeStep( ref Header hdr, int dstStart, int offset, int dstBytesLeftIn, int src, int srcBytesLeft, out int srcUsed, out int dstUsed )
	{
		int srcIn = src;
		int srcEnd = src + srcBytesLeft;
		srcUsed = dstUsed = 0;

		if ( (offset & 0x3FFFF) == 0 )
		{
			int b = M[src];
			if ( (b & 0xF) != 0xC || ((b >> 4) & 3) != 0 ) return false;
			hdr.Uncompressed = ((b >> 6) & 1) != 0;
			b = M[src + 1];
			hdr.DecoderType = b & 0x7F;
			hdr.UseChecksums = (b >> 7) != 0;
			src += 2;
		}

		if ( hdr.DecoderType != 6 ) return false;

		int dstBytesLeft = Math.Min( 0x40000, dstBytesLeftIn );

		if ( hdr.Uncompressed )
		{
			if ( srcEnd - src < dstBytesLeft ) return true;
			Buffer.BlockCopy( M, src, M, dstStart + offset, dstBytesLeft );
			srcUsed = (src - srcIn) + dstBytesLeft;
			dstUsed = dstBytesLeft;
			return true;
		}

		// Quantum header
		uint v = (uint)((M[src] << 16) | (M[src + 1] << 8) | M[src + 2]);
		uint size = v & 0x3FFFF;
		uint compressedSize;
		uint checksum = 0;
		if ( size != 0x3FFFF )
		{
			compressedSize = size + 1;
			src += hdr.UseChecksums ? 6 : 3;
		}
		else if ( (v >> 18) == 1 )
		{
			checksum = M[src + 3];
			compressedSize = 0;
			src += 4;
		}
		else return false;

		if ( src > srcEnd ) return false;
		if ( (uint)(srcEnd - src) < compressedSize ) return true;
		if ( compressedSize > (uint)dstBytesLeft ) return false;

		if ( compressedSize == 0 )
		{
			M.AsSpan( dstStart + offset, dstBytesLeft ).Fill( (byte)checksum );
			srcUsed = src - srcIn;
			dstUsed = dstBytesLeft;
			return true;
		}

		// Checksums are not verified (the original doesn't implement the CRC either).

		if ( compressedSize == dstBytesLeft )
		{
			Buffer.BlockCopy( M, src, M, dstStart + offset, dstBytesLeft );
			srcUsed = (src - srcIn) + dstBytesLeft;
			dstUsed = dstBytesLeft;
			return true;
		}

		int n = DecodeQuantum( dstStart + offset, dstStart + offset + dstBytesLeft, dstStart, src, src + (int)compressedSize, _scratchBase, _scratchEnd );
		if ( n != compressedSize ) return false;

		srcUsed = (src - srcIn) + n;
		dstUsed = dstBytesLeft;
		return true;
	}

	int DecodeQuantum( int dst, int dstEnd, int dstStart, int src, int srcEnd, int scratch, int scratchEnd )
	{
		int srcIn = src;
		while ( dstEnd - dst != 0 )
		{
			int dstCount = Math.Min( dstEnd - dst, 0x20000 );
			if ( srcEnd - src < 4 ) return -1;
			int chunkhdr = M[src + 2] | M[src + 1] << 8 | M[src] << 16;
			int srcUsed;
			if ( (chunkhdr & 0x800000) == 0 )
			{
				// Stored as entropy without any match copying.
				int outp = dst;
				srcUsed = DecodeBytes( ref outp, src, srcEnd, out int written, dstCount, false, scratch, scratchEnd );
				if ( srcUsed < 0 || written != dstCount ) return -1;
			}
			else
			{
				src += 3;
				srcUsed = chunkhdr & 0x7FFFF;
				int mode = (chunkhdr >> 19) & 0xF;
				if ( srcEnd - src < srcUsed ) return -1;
				if ( srcUsed < dstCount )
				{
					int scratchUsage = Math.Min( Math.Min( 3 * dstCount + 32 + 0xd000, 0x6C000 ), scratchEnd - scratch );
					if ( scratchUsage < LzTableHeader ) return -1;
					if ( !ReadLzTable( mode, src, src + srcUsed, dst, dstCount, dst - dstStart, scratch + LzTableHeader, scratch + scratchUsage ) ) return -1;
					if ( !ProcessLzRuns( mode, dst, dstCount, dst - dstStart ) ) return -1;
				}
				else if ( srcUsed > dstCount || mode != 0 ) return -1;
				else Buffer.BlockCopy( M, src, M, dst, dstCount );
			}
			src += srcUsed;
			dst += dstCount;
		}
		return src - srcIn;
	}

	// ---------------------------------------------------------------- memory helpers

	uint Rd8( int p ) => (uint)p < (uint)M.Length ? M[p] : 0u;
	uint U16( int p ) => Rd8( p ) | Rd8( p + 1 ) << 8;
	uint U32( int p ) => Rd8( p ) | Rd8( p + 1 ) << 8 | Rd8( p + 2 ) << 16 | Rd8( p + 3 ) << 24;
	uint U32BE( int p ) => Rd8( p ) << 24 | Rd8( p + 1 ) << 16 | Rd8( p + 2 ) << 8 | Rd8( p + 3 );

	static uint Bswap32( uint v ) => (v >> 24) | ((v >> 8) & 0xFF00) | ((v << 8) & 0xFF0000) | (v << 24);
	static int Bsr( uint x ) => 31 - BitOperations.LeadingZeroCount( x );
	static int Bsf( uint x ) => BitOperations.TrailingZeroCount( x );
	static int Clz( uint x ) => BitOperations.LeadingZeroCount( x );
	static uint Rotl( uint x, int n ) => BitOperations.RotateLeft( x, n );

	void Copy( int dst, int src, int len )
	{
		// Forward byte copy: matches the original's overlapping-match semantics.
		for ( int i = 0; i < len; i++ ) M[dst + i] = M[src + i];
	}

	// ---------------------------------------------------------------- bit readers

	struct BitReader
	{
		public int P, PEnd;
		public uint Bits;
		public int BitPos;
	}

	void Refill( ref BitReader b )
	{
		while ( b.BitPos > 0 )
		{
			b.Bits |= (b.P < b.PEnd ? Rd8( b.P ) : 0u) << b.BitPos;
			b.BitPos -= 8;
			b.P++;
		}
	}

	void RefillBackwards( ref BitReader b )
	{
		while ( b.BitPos > 0 )
		{
			b.P--;
			b.Bits |= (b.P >= b.PEnd ? Rd8( b.P ) : 0u) << b.BitPos;
			b.BitPos -= 8;
		}
	}

	int ReadBit( ref BitReader b )
	{
		Refill( ref b );
		return ReadBitNoRefill( ref b );
	}

	static int ReadBitNoRefill( ref BitReader b )
	{
		int r = (int)(b.Bits >> 31);
		b.Bits <<= 1;
		b.BitPos += 1;
		return r;
	}

	static int ReadBitsNoRefill( ref BitReader b, int n )
	{
		int r = (int)(b.Bits >> (32 - n));
		b.Bits = n >= 32 ? 0 : b.Bits << n;
		b.BitPos += n;
		return r;
	}

	static int ReadBitsNoRefillZero( ref BitReader b, int n )
	{
		int r = (int)(b.Bits >> 1 >> (31 - n));
		b.Bits <<= n;
		b.BitPos += n;
		return r;
	}

	uint ReadMoreThan24Bits( ref BitReader b, int n )
	{
		uint rv;
		if ( n <= 24 ) rv = (uint)ReadBitsNoRefillZero( ref b, n );
		else
		{
			rv = (uint)ReadBitsNoRefill( ref b, 24 ) << (n - 24);
			Refill( ref b );
			rv += (uint)ReadBitsNoRefill( ref b, n - 24 );
		}
		Refill( ref b );
		return rv;
	}

	uint ReadMoreThan24BitsB( ref BitReader b, int n )
	{
		uint rv;
		if ( n <= 24 ) rv = (uint)ReadBitsNoRefillZero( ref b, n );
		else
		{
			rv = (uint)ReadBitsNoRefill( ref b, 24 ) << (n - 24);
			RefillBackwards( ref b );
			rv += (uint)ReadBitsNoRefill( ref b, n - 24 );
		}
		RefillBackwards( ref b );
		return rv;
	}

	uint ReadDistance( ref BitReader b, uint v, bool backwards )
	{
		uint w, m, rv;
		int n;
		if ( v < 0xF0 )
		{
			n = (int)(v >> 4) + 4;
			w = Rotl( b.Bits | 1, n );
			b.BitPos += n;
			m = (2u << n) - 1;
			b.Bits = w & ~m;
			rv = ((w & m) << 4) + (v & 0xF) - 248;
		}
		else
		{
			n = (int)(v - 0xF0) + 4;
			w = Rotl( b.Bits | 1, n );
			b.BitPos += n;
			m = (2u << n) - 1;
			b.Bits = w & ~m;
			rv = 8322816 + ((w & m) << 12);
			if ( backwards ) RefillBackwards( ref b ); else Refill( ref b );
			rv += b.Bits >> 20;
			b.BitPos += 12;
			b.Bits <<= 12;
		}
		if ( backwards ) RefillBackwards( ref b ); else Refill( ref b );
		return rv;
	}

	bool ReadLength( ref BitReader b, out uint v, bool backwards )
	{
		v = 0;
		int n = Clz( b.Bits );
		if ( n > 12 ) return false;
		b.BitPos += n;
		b.Bits <<= n;
		if ( backwards ) RefillBackwards( ref b ); else Refill( ref b );
		n += 7;
		b.BitPos += n;
		v = (b.Bits >> (32 - n)) - 64;
		b.Bits <<= n;
		if ( backwards ) RefillBackwards( ref b ); else Refill( ref b );
		return true;
	}

	// ---------------------------------------------------------------- entropy-coded byte arrays

	int GetBlockSize( int src, int srcEnd, out int destSize, int destCapacity )
	{
		int srcOrg = src;
		int srcSize, dstSize;
		destSize = 0;

		if ( srcEnd - src < 2 ) return -1;

		int chunkType = (M[src] >> 4) & 0x7;
		if ( chunkType == 0 )
		{
			if ( M[src] >= 0x80 )
			{
				srcSize = ((M[src] << 8) | M[src + 1]) & 0xFFF;
				src += 2;
			}
			else
			{
				if ( srcEnd - src < 3 ) return -1;
				srcSize = (M[src] << 16) | (M[src + 1] << 8) | M[src + 2];
				if ( (srcSize & ~0x3ffff) != 0 ) return -1;
				src += 3;
			}
			if ( srcSize > destCapacity || srcEnd - src < srcSize ) return -1;
			destSize = srcSize;
			return src + srcSize - srcOrg;
		}

		if ( chunkType >= 6 ) return -1;

		if ( M[src] >= 0x80 )
		{
			if ( srcEnd - src < 3 ) return -1;
			uint bits = (uint)((M[src] << 16) | (M[src + 1] << 8) | M[src + 2]);
			srcSize = (int)(bits & 0x3ff);
			dstSize = srcSize + (int)((bits >> 10) & 0x3ff) + 1;
			src += 3;
		}
		else
		{
			if ( srcEnd - src < 5 ) return -1;
			uint bits = (uint)((M[src + 1] << 24) | (M[src + 2] << 16) | (M[src + 3] << 8) | M[src + 4]);
			srcSize = (int)(bits & 0x3ffff);
			dstSize = (int)((((bits >> 18) | ((uint)M[src] << 14)) & 0x3FFFF) + 1);
			if ( srcSize >= dstSize ) return -1;
			src += 5;
		}
		if ( srcEnd - src < srcSize || dstSize > destCapacity ) return -1;
		destSize = dstSize;
		return srcSize;
	}

	int DecodeBytes( ref int output, int src, int srcEnd, out int decodedSize, long outputSize, bool forceMemmove, int scratch, int scratchEnd )
	{
		int srcOrg = src;
		int srcSize, dstSize;
		decodedSize = 0;

		if ( srcEnd - src < 2 ) return -1;

		int chunkType = (M[src] >> 4) & 0x7;
		if ( chunkType == 0 )
		{
			if ( M[src] >= 0x80 )
			{
				srcSize = ((M[src] << 8) | M[src + 1]) & 0xFFF;
				src += 2;
			}
			else
			{
				if ( srcEnd - src < 3 ) return -1;
				srcSize = (M[src] << 16) | (M[src + 1] << 8) | M[src + 2];
				if ( (srcSize & ~0x3ffff) != 0 ) return -1;
				src += 3;
			}
			if ( srcSize > outputSize || srcEnd - src < srcSize ) return -1;
			decodedSize = srcSize;
			if ( forceMemmove ) Buffer.BlockCopy( M, src, M, output, srcSize );
			else output = src;
			return src + srcSize - srcOrg;
		}

		if ( M[src] >= 0x80 )
		{
			if ( srcEnd - src < 3 ) return -1;
			uint bits = (uint)((M[src] << 16) | (M[src + 1] << 8) | M[src + 2]);
			srcSize = (int)(bits & 0x3ff);
			dstSize = srcSize + (int)((bits >> 10) & 0x3ff) + 1;
			src += 3;
		}
		else
		{
			if ( srcEnd - src < 5 ) return -1;
			uint bits = (uint)((M[src + 1] << 24) | (M[src + 2] << 16) | (M[src + 3] << 8) | M[src + 4]);
			srcSize = (int)(bits & 0x3ffff);
			dstSize = (int)((((bits >> 18) | ((uint)M[src] << 14)) & 0x3FFFF) + 1);
			if ( srcSize >= dstSize ) return -1;
			src += 5;
		}
		if ( srcEnd - src < srcSize || dstSize > outputSize ) return -1;

		int dst = output;
		if ( dst == scratch )
		{
			if ( scratchEnd - scratch < dstSize ) return -1;
			scratch += dstSize;
		}

		int srcUsed = -1;
		switch ( chunkType )
		{
			case 2:
			case 4:
				srcUsed = DecodeBytesType12( src, srcSize, dst, dstSize, chunkType >> 1 );
				break;
			case 5:
				srcUsed = DecodeRecursive( src, srcSize, dst, dstSize, scratch, scratchEnd );
				break;
			case 3:
				srcUsed = DecodeRle( src, srcSize, dst, dstSize, scratch, scratchEnd );
				break;
			case 1:
				srcUsed = DecodeTans( src, srcSize, dst, dstSize, scratch, scratchEnd );
				break;
		}
		if ( srcUsed != srcSize ) return -1;
		decodedSize = dstSize;
		return src + srcSize - srcOrg;
	}

	// ---------------------------------------------------------------- huffman

	static readonly uint[] CodePrefixOrg = { 0x0, 0x0, 0x2, 0x6, 0xE, 0x1E, 0x3E, 0x7E, 0xFE, 0x1FE, 0x2FE, 0x3FE };

	readonly byte[] _huffLen = new byte[2048 + 16];
	readonly byte[] _huffSym = new byte[2048 + 16];
	readonly byte[] _revLen = new byte[2048];
	readonly byte[] _revSym = new byte[2048];
	readonly byte[] _syms = new byte[1280];
	readonly uint[] _codePrefix = new uint[12];
	readonly byte[] _codeLen = new byte[512 + 32];
	readonly ushort[] _rangeSym = new ushort[136];
	readonly ushort[] _rangeNum = new ushort[136];

	static readonly int[] Reverse11 = BuildReverse11();

	static int[] BuildReverse11()
	{
		var r = new int[2048];
		for ( int i = 0; i < 2048; i++ )
		{
			int v = 0;
			for ( int b = 0; b < 11; b++ ) if ( (i & (1 << b)) != 0 ) v |= 1 << (10 - b);
			r[i] = v;
		}
		return r;
	}

	int DecodeBytesType12( int src, int srcSize, int output, int outputSize, int type )
	{
		int srcEnd = src + srcSize;
		var bits = new BitReader { BitPos = 24, Bits = 0, P = src, PEnd = srcEnd };
		Refill( ref bits );

		Array.Copy( CodePrefixOrg, _codePrefix, 12 );
		int numSyms;
		if ( ReadBitNoRefill( ref bits ) == 0 ) numSyms = HuffReadCodeLengthsOld( ref bits, _syms, _codePrefix );
		else if ( ReadBitNoRefill( ref bits ) == 0 ) numSyms = HuffReadCodeLengthsNew( ref bits, _syms, _codePrefix );
		else return -1;

		if ( numSyms < 1 ) return -1;
		src = bits.P - ((24 - bits.BitPos) / 8);

		if ( numSyms == 1 )
		{
			M.AsSpan( output, outputSize ).Fill( _syms[0] );
			return src - srcEnd;
		}

		if ( !HuffMakeLut( CodePrefixOrg, _codePrefix, _syms ) ) return -1;

		for ( int i = 0; i < 2048; i++ )
		{
			_revLen[i] = _huffLen[Reverse11[i]];
			_revSym[i] = _huffSym[Reverse11[i]];
		}

		if ( type == 1 )
		{
			if ( src + 3 > srcEnd ) return -1;
			int splitMid = (int)U16( src );
			src += 2;
			if ( !DecodeBytesCore( output, output + outputSize, src, src + splitMid, srcEnd ) ) return -1;
		}
		else
		{
			if ( src + 6 > srcEnd ) return -1;
			int halfOutputSize = (outputSize + 1) >> 1;
			int splitMid = (int)(U32( src ) & 0xFFFFFF);
			src += 3;
			if ( splitMid > srcEnd - src ) return -1;
			int srcMid = src + splitMid;
			int splitLeft = (int)U16( src );
			src += 2;
			if ( srcMid - src < splitLeft + 2 || srcEnd - srcMid < 3 ) return -1;
			int splitRight = (int)U16( srcMid );
			if ( srcEnd - (srcMid + 2) < splitRight + 2 ) return -1;

			if ( !DecodeBytesCore( output, output + halfOutputSize, src, src + splitLeft, srcMid ) ) return -1;
			if ( !DecodeBytesCore( output + halfOutputSize, output + outputSize, srcMid + 2, srcMid + 2 + splitRight, srcEnd ) ) return -1;
		}
		return srcSize;
	}

	/// <summary>Three-stream huffman decode: two forward streams (src, srcMid) and one backward (srcEnd).</summary>
	bool DecodeBytesCore( int dst, int dstEnd, int src, int srcMid, int srcEnd )
	{
		int srcMidOrg = srcMid;
		int hrSrcEnd = srcEnd;
		uint srcBits = 0, srcMidBits = 0, srcEndBits = 0;
		int srcBitpos = 0, srcMidBitpos = 0, srcEndBitpos = 0;
		int k, n;
		var lenT = _revLen;
		var symT = _revSym;

		if ( src > srcMid ) return false;

		if ( hrSrcEnd - srcMid >= 4 && dstEnd - dst >= 6 )
		{
			dstEnd -= 5;
			srcEnd -= 4;

			while ( dst < dstEnd && src <= srcMid && srcMid <= srcEnd )
			{
				srcBits |= U32( src ) << srcBitpos;
				src += (31 - srcBitpos) >> 3;

				srcEndBits |= Bswap32( U32( srcEnd ) ) << srcEndBitpos;
				srcEnd -= (31 - srcEndBitpos) >> 3;

				srcMidBits |= U32( srcMid ) << srcMidBitpos;
				srcMid += (31 - srcMidBitpos) >> 3;

				srcBitpos |= 0x18;
				srcEndBitpos |= 0x18;
				srcMidBitpos |= 0x18;

				k = (int)(srcBits & 0x7FF); n = lenT[k]; srcBits >>= n; srcBitpos -= n; M[dst] = symT[k];
				k = (int)(srcEndBits & 0x7FF); n = lenT[k]; srcEndBits >>= n; srcEndBitpos -= n; M[dst + 1] = symT[k];
				k = (int)(srcMidBits & 0x7FF); n = lenT[k]; srcMidBits >>= n; srcMidBitpos -= n; M[dst + 2] = symT[k];
				k = (int)(srcBits & 0x7FF); n = lenT[k]; srcBits >>= n; srcBitpos -= n; M[dst + 3] = symT[k];
				k = (int)(srcEndBits & 0x7FF); n = lenT[k]; srcEndBits >>= n; srcEndBitpos -= n; M[dst + 4] = symT[k];
				k = (int)(srcMidBits & 0x7FF); n = lenT[k]; srcMidBits >>= n; srcMidBitpos -= n; M[dst + 5] = symT[k];
				dst += 6;
			}
			dstEnd += 5;

			src -= srcBitpos >> 3;
			srcBitpos &= 7;

			srcEnd += 4 + (srcEndBitpos >> 3);
			srcEndBitpos &= 7;

			srcMid -= srcMidBitpos >> 3;
			srcMidBitpos &= 7;
		}

		for (;;)
		{
			if ( dst >= dstEnd ) break;

			if ( srcMid - src <= 1 )
			{
				if ( srcMid - src == 1 ) srcBits |= Rd8( src ) << srcBitpos;
			}
			else srcBits |= U16( src ) << srcBitpos;

			k = (int)(srcBits & 0x7FF);
			n = lenT[k];
			srcBitpos -= n;
			srcBits >>= n;
			M[dst++] = symT[k];
			src += (7 - srcBitpos) >> 3;
			srcBitpos &= 7;

			if ( dst < dstEnd )
			{
				if ( srcEnd - srcMid <= 1 )
				{
					if ( srcEnd - srcMid == 1 )
					{
						srcEndBits |= Rd8( srcMid ) << srcEndBitpos;
						srcMidBits |= Rd8( srcMid ) << srcMidBitpos;
					}
				}
				else
				{
					uint v = U16( srcEnd - 2 );
					srcEndBits |= (((v >> 8) | (v << 8)) & 0xffff) << srcEndBitpos;
					srcMidBits |= U16( srcMid ) << srcMidBitpos;
				}
				n = lenT[srcEndBits & 0x7FF];
				M[dst++] = symT[srcEndBits & 0x7FF];
				srcEndBitpos -= n;
				srcEndBits >>= n;
				srcEnd -= (7 - srcEndBitpos) >> 3;
				srcEndBitpos &= 7;
				if ( dst < dstEnd )
				{
					n = lenT[srcMidBits & 0x7FF];
					M[dst++] = symT[srcMidBits & 0x7FF];
					srcMidBitpos -= n;
					srcMidBits >>= n;
					srcMid += (7 - srcMidBitpos) >> 3;
					srcMidBitpos &= 7;
				}
			}
			if ( src > srcMid || srcMid > srcEnd ) return false;
		}
		return src == srcMidOrg && srcEnd == srcMid;
	}

	int HuffReadCodeLengthsOld( ref BitReader bits, byte[] syms, uint[] codePrefix )
	{
		if ( ReadBitNoRefill( ref bits ) != 0 )
		{
			int n, sym = 0, codelen, numSymbols = 0;
			int avgBitsX4 = 32;
			int forcedBits = ReadBitsNoRefill( ref bits, 2 );

			uint thresForValidGammaBits = 1u << (31 - (20 >> forcedBits));
			bool skipZeros = ReadBit( ref bits ) != 0;
			do
			{
				if ( !skipZeros )
				{
					// Run of zeros
					if ( (bits.Bits & 0xff000000) == 0 ) return -1;
					sym += ReadBitsNoRefill( ref bits, 2 * (Clz( bits.Bits ) + 1) ) - 2 + 1;
					if ( sym >= 256 ) break;
				}
				skipZeros = false;

				Refill( ref bits );
				if ( (bits.Bits & 0xff000000) == 0 ) return -1;
				n = ReadBitsNoRefill( ref bits, 2 * (Clz( bits.Bits ) + 1) ) - 2 + 1;
				if ( sym + n > 256 ) return -1;
				Refill( ref bits );
				numSymbols += n;
				do
				{
					if ( bits.Bits < thresForValidGammaBits ) return -1;

					int lz = Clz( bits.Bits );
					int v = ReadBitsNoRefill( ref bits, lz + forcedBits + 1 ) + ((lz - 1) << forcedBits);
					codelen = (-(v & 1) ^ (v >> 1)) + ((avgBitsX4 + 2) >> 2);
					if ( codelen < 1 || codelen > 11 ) return -1;
					avgBitsX4 = codelen + ((3 * avgBitsX4 + 2) >> 2);
					Refill( ref bits );
					syms[codePrefix[codelen]++] = (byte)sym++;
				} while ( --n != 0 );
			} while ( sym != 256 );
			return sym == 256 && numSymbols >= 2 ? numSymbols : -1;
		}
		else
		{
			// Sparse symbol encoding
			int numSymbols = ReadBitsNoRefill( ref bits, 8 );
			if ( numSymbols == 0 ) return -1;
			if ( numSymbols == 1 )
			{
				syms[0] = (byte)ReadBitsNoRefill( ref bits, 8 );
			}
			else
			{
				int codelenBits = ReadBitsNoRefill( ref bits, 3 );
				if ( codelenBits > 4 ) return -1;
				for ( int i = 0; i < numSymbols; i++ )
				{
					Refill( ref bits );
					int sym = ReadBitsNoRefill( ref bits, 8 );
					int codelen = ReadBitsNoRefillZero( ref bits, codelenBits ) + 1;
					if ( codelen > 11 ) return -1;
					syms[codePrefix[codelen]++] = (byte)sym;
				}
			}
			return numSymbols;
		}
	}

	static int ReadFluff( ref BitReader bits, int numSymbols )
	{
		if ( numSymbols == 256 ) return 0;

		int x = 257 - numSymbols;
		if ( x > numSymbols ) x = numSymbols;
		x *= 2;

		int y = Bsr( (uint)(x - 1) ) + 1;

		uint v = bits.Bits >> (32 - y);
		uint z = (1u << y) - (uint)x;

		if ( (v >> 1) >= z )
		{
			bits.Bits <<= y;
			bits.BitPos += y;
			return (int)(v - z);
		}
		bits.Bits <<= (y - 1);
		bits.BitPos += (y - 1);
		return (int)(v >> 1);
	}

	struct BitReader2
	{
		public int P, PEnd;
		public uint BitPos;
	}

	static readonly uint[] RiceCodeBits2Value = {
		0x80000000, 0x00000007, 0x10000006, 0x00000006, 0x20000005, 0x00000105, 0x10000005, 0x00000005,
		0x30000004, 0x00000204, 0x10000104, 0x00000104, 0x20000004, 0x00010004, 0x10000004, 0x00000004,
		0x40000003, 0x00000303, 0x10000203, 0x00000203, 0x20000103, 0x00010103, 0x10000103, 0x00000103,
		0x30000003, 0x00020003, 0x10010003, 0x00010003, 0x20000003, 0x01000003, 0x10000003, 0x00000003,
		0x50000002, 0x00000402, 0x10000302, 0x00000302, 0x20000202, 0x00010202, 0x10000202, 0x00000202,
		0x30000102, 0x00020102, 0x10010102, 0x00010102, 0x20000102, 0x01000102, 0x10000102, 0x00000102,
		0x40000002, 0x00030002, 0x10020002, 0x00020002, 0x20010002, 0x01010002, 0x10010002, 0x00010002,
		0x30000002, 0x02000002, 0x11000002, 0x01000002, 0x20000002, 0x00000012, 0x10000002, 0x00000002,
		0x60000001, 0x00000501, 0x10000401, 0x00000401, 0x20000301, 0x00010301, 0x10000301, 0x00000301,
		0x30000201, 0x00020201, 0x10010201, 0x00010201, 0x20000201, 0x01000201, 0x10000201, 0x00000201,
		0x40000101, 0x00030101, 0x10020101, 0x00020101, 0x20010101, 0x01010101, 0x10010101, 0x00010101,
		0x30000101, 0x02000101, 0x11000101, 0x01000101, 0x20000101, 0x00000111, 0x10000101, 0x00000101,
		0x50000001, 0x00040001, 0x10030001, 0x00030001, 0x20020001, 0x01020001, 0x10020001, 0x00020001,
		0x30010001, 0x02010001, 0x11010001, 0x01010001, 0x20010001, 0x00010011, 0x10010001, 0x00010001,
		0x40000001, 0x03000001, 0x12000001, 0x02000001, 0x21000001, 0x01000011, 0x11000001, 0x01000001,
		0x30000001, 0x00000021, 0x10000011, 0x00000011, 0x20000001, 0x00001001, 0x10000001, 0x00000001,
		0x70000000, 0x00000600, 0x10000500, 0x00000500, 0x20000400, 0x00010400, 0x10000400, 0x00000400,
		0x30000300, 0x00020300, 0x10010300, 0x00010300, 0x20000300, 0x01000300, 0x10000300, 0x00000300,
		0x40000200, 0x00030200, 0x10020200, 0x00020200, 0x20010200, 0x01010200, 0x10010200, 0x00010200,
		0x30000200, 0x02000200, 0x11000200, 0x01000200, 0x20000200, 0x00000210, 0x10000200, 0x00000200,
		0x50000100, 0x00040100, 0x10030100, 0x00030100, 0x20020100, 0x01020100, 0x10020100, 0x00020100,
		0x30010100, 0x02010100, 0x11010100, 0x01010100, 0x20010100, 0x00010110, 0x10010100, 0x00010100,
		0x40000100, 0x03000100, 0x12000100, 0x02000100, 0x21000100, 0x01000110, 0x11000100, 0x01000100,
		0x30000100, 0x00000120, 0x10000110, 0x00000110, 0x20000100, 0x00001100, 0x10000100, 0x00000100,
		0x60000000, 0x00050000, 0x10040000, 0x00040000, 0x20030000, 0x01030000, 0x10030000, 0x00030000,
		0x30020000, 0x02020000, 0x11020000, 0x01020000, 0x20020000, 0x00020010, 0x10020000, 0x00020000,
		0x40010000, 0x03010000, 0x12010000, 0x02010000, 0x21010000, 0x01010010, 0x11010000, 0x01010000,
		0x30010000, 0x00010020, 0x10010010, 0x00010010, 0x20010000, 0x00011000, 0x10010000, 0x00010000,
		0x50000000, 0x04000000, 0x13000000, 0x03000000, 0x22000000, 0x02000010, 0x12000000, 0x02000000,
		0x31000000, 0x01000020, 0x11000010, 0x01000010, 0x21000000, 0x01001000, 0x11000000, 0x01000000,
		0x40000000, 0x00000030, 0x10000020, 0x00000020, 0x20000010, 0x00001010, 0x10000010, 0x00000010,
		0x30000000, 0x00002000, 0x10001000, 0x00001000, 0x20000000, 0x00100000, 0x10000000, 0x00000000,
	};

	static readonly byte[] RiceCodeBits2Len = BuildRiceLen();

	// Number of set bits: same values as the original's kRiceCodeBits2Len table.
	static byte[] BuildRiceLen()
	{
		var t = new byte[256];
		for ( int i = 0; i < 256; i++ ) t[i] = (byte)BitOperations.PopCount( (uint)i );
		return t;
	}

	static void WriteU32( byte[] a, int i, uint v )
	{
		a[i] = (byte)v; a[i + 1] = (byte)(v >> 8); a[i + 2] = (byte)(v >> 16); a[i + 3] = (byte)(v >> 24);
	}

	static ulong ReadU64( byte[] a, int i )
	{
		ulong v = 0;
		for ( int k = 7; k >= 0; k-- ) v = (v << 8) | a[i + k];
		return v;
	}

	static void WriteU64( byte[] a, int i, ulong v )
	{
		for ( int k = 0; k < 8; k++ ) { a[i + k] = (byte)v; v >>= 8; }
	}

	static ulong Bswap64( ulong v )
	{
		ulong r = 0;
		for ( int k = 0; k < 8; k++ ) { r = (r << 8) | (v & 0xFF); v >>= 8; }
		return r;
	}

	bool DecodeGolombRiceLengths( byte[] dstArr, int size, ref BitReader2 br )
	{
		int p = br.P, pEnd = br.PEnd;
		int dst = 0, dstEnd = size;
		if ( p >= pEnd ) return false;

		int count = -(int)br.BitPos;
		uint v = Rd8( p++ ) & (255u >> (int)br.BitPos);
		for (;;)
		{
			if ( v == 0 ) count += 8;
			else
			{
				uint x = RiceCodeBits2Value[v];
				WriteU32( dstArr, dst, unchecked((uint)count + (x & 0x0f0f0f0f)) );
				WriteU32( dstArr, dst + 4, (x >> 4) & 0x0f0f0f0f );
				dst += RiceCodeBits2Len[v];
				if ( dst >= dstEnd ) break;
				count = (int)(x >> 28);
			}
			if ( p >= pEnd ) return false;
			v = Rd8( p++ );
		}
		// went too far, step back
		if ( dst > dstEnd )
		{
			int n = dst - dstEnd;
			do v &= v - 1; while ( --n != 0 );
		}
		// step back if byte not finished
		uint bitpos = 0;
		if ( (v & 1) == 0 )
		{
			p--;
			bitpos = (uint)(8 - Bsf( v ));
		}
		br.P = p;
		br.BitPos = bitpos;
		return true;
	}

	bool DecodeGolombRiceBits( byte[] dstArr, int size, int bitcount, ref BitReader2 br )
	{
		if ( bitcount == 0 ) return true;
		int dst = 0, dstEnd = size;
		int p = br.P;
		int bitpos = (int)br.BitPos;

		uint bitsRequired = (uint)(bitpos + bitcount * size);
		uint bytesRequired = (bitsRequired + 7) >> 3;
		if ( bytesRequired > br.PEnd - p ) return false;

		br.P = p + (int)(bitsRequired >> 3);
		br.BitPos = bitsRequired & 7;

		ulong bak = ReadU64( dstArr, dstEnd );

		if ( bitcount < 2 )
		{
			do
			{
				ulong bits = (byte)(U32BE( p ) >> (24 - bitpos));
				p += 1;
				bits = (bits | (bits << 28)) & 0xF0000000Ful;
				bits = (bits | (bits << 14)) & 0x3000300030003ul;
				bits = (bits | (bits << 7)) & 0x0101010101010101ul;
				WriteU64( dstArr, dst, ReadU64( dstArr, dst ) * 2 + Bswap64( bits ) );
				dst += 8;
			} while ( dst < dstEnd );
		}
		else if ( bitcount == 2 )
		{
			do
			{
				ulong bits = (ushort)(U32BE( p ) >> (16 - bitpos));
				p += 2;
				bits = (bits | (bits << 24)) & 0xFF000000FFul;
				bits = (bits | (bits << 12)) & 0xF000F000F000Ful;
				bits = (bits | (bits << 6)) & 0x0303030303030303ul;
				WriteU64( dstArr, dst, ReadU64( dstArr, dst ) * 4 + Bswap64( bits ) );
				dst += 8;
			} while ( dst < dstEnd );
		}
		else
		{
			do
			{
				ulong bits = (U32BE( p ) >> (8 - bitpos)) & 0xffffff;
				p += 3;
				bits = (bits | (bits << 20)) & 0xFFF00000FFFul;
				bits = (bits | (bits << 10)) & 0x3F003F003F003Ful;
				bits = (bits | (bits << 5)) & 0x0707070707070707ul;
				WriteU64( dstArr, dst, ReadU64( dstArr, dst ) * 8 + Bswap64( bits ) );
				dst += 8;
			} while ( dst < dstEnd );
		}
		WriteU64( dstArr, dstEnd, bak );
		return true;
	}

	int HuffConvertToRanges( ushort[] rangeSym, ushort[] rangeNum, int numSymbols, int P, byte[] symlenArr, int symlen, ref BitReader bits )
	{
		int numRanges = P >> 1, v, symIdx = 0;

		// Start with space?
		if ( (P & 1) != 0 )
		{
			Refill( ref bits );
			v = symlenArr[symlen++];
			if ( v >= 8 ) return -1;
			symIdx = ReadBitsNoRefill( ref bits, v + 1 ) + (1 << (v + 1)) - 1;
		}
		int symsUsed = 0;

		for ( int i = 0; i < numRanges; i++ )
		{
			Refill( ref bits );
			v = symlenArr[symlen];
			if ( v >= 9 ) return -1;
			int num = ReadBitsNoRefillZero( ref bits, v ) + (1 << v);
			v = symlenArr[symlen + 1];
			if ( v >= 8 ) return -1;
			int space = ReadBitsNoRefill( ref bits, v + 1 ) + (1 << (v + 1)) - 1;
			rangeSym[i] = (ushort)symIdx;
			rangeNum[i] = (ushort)num;
			symsUsed += num;
			symIdx += num + space;
			symlen += 2;
		}

		if ( symIdx >= 256 || symsUsed >= numSymbols || symIdx + numSymbols - symsUsed > 256 ) return -1;

		rangeSym[numRanges] = (ushort)symIdx;
		rangeNum[numRanges] = (ushort)(numSymbols - symsUsed);
		return numRanges + 1;
	}

	int HuffReadCodeLengthsNew( ref BitReader bits, byte[] syms, uint[] codePrefix )
	{
		int forcedBits = ReadBitsNoRefill( ref bits, 2 );
		int numSymbols = ReadBitsNoRefill( ref bits, 8 ) + 1;
		int fluff = ReadFluff( ref bits, numSymbols );

		var codeLen = _codeLen;
		Array.Clear( codeLen );
		var br2 = new BitReader2
		{
			BitPos = (uint)((bits.BitPos - 24) & 7),
			PEnd = bits.PEnd,
			P = bits.P - (int)((uint)(24 - bits.BitPos + 7) >> 3)
		};

		if ( !DecodeGolombRiceLengths( codeLen, numSymbols + fluff, ref br2 ) ) return -1;
		Array.Clear( codeLen, numSymbols + fluff, 16 );
		if ( !DecodeGolombRiceBits( codeLen, numSymbols, forcedBits, ref br2 ) ) return -1;

		// Reset the bits decoder.
		bits.BitPos = 24;
		bits.P = br2.P;
		bits.Bits = 0;
		Refill( ref bits );
		bits.Bits <<= (int)br2.BitPos;
		bits.BitPos += (int)br2.BitPos;

		uint runningSum = 0x1e;
		for ( int i = 0; i < numSymbols; i++ )
		{
			int v = codeLen[i];
			v = -(v & 1) ^ (v >> 1);
			codeLen[i] = (byte)(v + (int)(runningSum >> 2) + 1);
			if ( codeLen[i] < 1 || codeLen[i] > 11 ) return -1;
			runningSum += (uint)v;
		}

		int ranges = HuffConvertToRanges( _rangeSym, _rangeNum, numSymbols, fluff, codeLen, numSymbols, ref bits );
		if ( ranges <= 0 ) return -1;

		int cp = 0;
		for ( int i = 0; i < ranges; i++ )
		{
			int sym = _rangeSym[i];
			int n = _rangeNum[i];
			do
			{
				syms[codePrefix[codeLen[cp++]]++] = (byte)sym++;
			} while ( --n != 0 );
		}
		return numSymbols;
	}

	bool HuffMakeLut( uint[] prefixOrg, uint[] prefixCur, byte[] syms )
	{
		uint currslot = 0;
		for ( int i = 1; i < 11; i++ )
		{
			uint start = prefixOrg[i];
			uint count = prefixCur[i] - start;
			if ( count != 0 )
			{
				uint stepsize = 1u << (11 - i);
				uint numToSet = count << (11 - i);
				if ( currslot + numToSet > 2048 ) return false;
				Array.Fill( _huffLen, (byte)i, (int)currslot, (int)numToSet );

				uint p = currslot;
				for ( uint j = 0; j != count; j++, p += stepsize )
					Array.Fill( _huffSym, syms[start + j], (int)p, (int)stepsize );
				currslot += numToSet;
			}
		}
		if ( prefixCur[11] - prefixOrg[11] != 0 )
		{
			uint numToSet = prefixCur[11] - prefixOrg[11];
			if ( currslot + numToSet > 2048 ) return false;
			Array.Fill( _huffLen, (byte)11, (int)currslot, (int)numToSet );
			Array.Copy( syms, (int)prefixOrg[11], _huffSym, (int)currslot, (int)numToSet );
			currslot += numToSet;
		}
		return currslot == 2048;
	}

	// ---------------------------------------------------------------- recursive / multi-array

	static readonly uint[] BitMasks = {
		0x1, 0x3, 0x7, 0xf, 0x1f, 0x3f, 0x7f, 0xff,
		0x1ff, 0x3ff, 0x7ff, 0xfff, 0x1fff, 0x3fff, 0x7fff, 0xffff,
		0x1ffff, 0x3ffff, 0x7ffff, 0xfffff, 0x1fffff, 0x3fffff, 0x7fffff,
		0xffffff, 0x1ffffff, 0x3ffffff, 0x7ffffff, 0xfffffff, 0x1fffffff, 0x3fffffff, 0x7fffffff, 0xffffffff
	};

	int DecodeRecursive( int src, int srcSize, int output, int outputSize, int scratch, int scratchEnd )
	{
		int srcOrg = src;
		int outputEnd = output + outputSize;
		int srcEnd = src + srcSize;

		if ( srcSize < 6 ) return -1;

		int n = M[src] & 0x7f;
		if ( n < 2 ) return -1;

		if ( (M[src] & 0x80) == 0 )
		{
			src++;
			do
			{
				int dec = DecodeBytes( ref output, src, srcEnd, out int decodedSize, outputEnd - output, true, scratch, scratchEnd );
				if ( dec < 0 ) return -1;
				output += decodedSize;
				src += dec;
			} while ( --n != 0 );
			if ( output != outputEnd ) return -1;
			return src - srcOrg;
		}
		else
		{
			var arrayData = new int[1];
			var arrayLen = new int[1];
			int dec = DecodeMultiArray( src, srcEnd, output, outputEnd, arrayData, arrayLen, 1, out int decodedSize, true, scratch, scratchEnd );
			if ( dec < 0 ) return -1;
			output += decodedSize;
			if ( output != outputEnd ) return -1;
			return dec;
		}
	}

	int DecodeMultiArray( int src, int srcEnd, int dst, int dstEnd, int[] arrayData, int[] arrayLens, int arrayCount,
		out int totalSizeOut, bool forceMemmove, int scratch, int scratchEnd )
	{
		int srcOrg = src;
		totalSizeOut = 0;

		if ( srcEnd - src < 4 ) return -1;

		int decodedSize;
		int numArraysInFile = M[src++];
		if ( (numArraysInFile & 0x80) == 0 ) return -1;
		numArraysInFile &= 0x3f;

		if ( dst == scratch )
		{
			scratch += (scratchEnd - scratch - 0xc000) >> 1;
			dstEnd = scratch;
		}

		int totalSize = 0;

		if ( numArraysInFile == 0 )
		{
			for ( int i = 0; i < arrayCount; i++ )
			{
				int chunkDst = dst;
				int dec = DecodeBytes( ref chunkDst, src, srcEnd, out decodedSize, dstEnd - dst, forceMemmove, scratch, scratchEnd );
				if ( dec < 0 ) return -1;
				dst += decodedSize;
				arrayLens[i] = decodedSize;
				arrayData[i] = chunkDst;
				src += dec;
				totalSize += decodedSize;
			}
			totalSizeOut = totalSize;
			return src - srcOrg;
		}

		var entropyArrayData = new int[32];
		var entropyArraySize = new int[32];

		int scratchCur = scratch;
		for ( int i = 0; i < numArraysInFile; i++ )
		{
			int chunkDst = scratchCur;
			int dec = DecodeBytes( ref chunkDst, src, srcEnd, out decodedSize, scratchEnd - scratchCur, forceMemmove, scratchCur, scratchEnd );
			if ( dec < 0 ) return -1;
			entropyArrayData[i] = chunkDst;
			entropyArraySize[i] = decodedSize;
			scratchCur += decodedSize;
			totalSize += decodedSize;
			src += dec;
		}
		totalSizeOut = totalSize;

		if ( srcEnd - src < 3 ) return -1;

		int Q = (int)U16( src );
		src += 2;

		if ( GetBlockSize( src, srcEnd, out int outSize, totalSize ) < 0 ) return -1;
		int numIndexes = outSize;

		int numLens = numIndexes - arrayCount;
		if ( numLens < 1 ) return -1;

		if ( scratchEnd - scratchCur < numIndexes ) return -1;
		int intervalLenlog2 = scratchCur;
		scratchCur += numIndexes;

		if ( scratchEnd - scratchCur < numIndexes ) return -1;
		int intervalIndexes = scratchCur;
		scratchCur += numIndexes;

		if ( (Q & 0x8000) != 0 )
		{
			int n = DecodeBytes( ref intervalIndexes, src, srcEnd, out int sizeOut, numIndexes, false, scratchCur, scratchEnd );
			if ( n < 0 || sizeOut != numIndexes ) return -1;
			src += n;

			for ( int i = 0; i < numIndexes; i++ )
			{
				int t = M[intervalIndexes + i];
				M[intervalLenlog2 + i] = (byte)(t >> 4);
				M[intervalIndexes + i] = (byte)(t & 0xF);
			}
			numLens = numIndexes;
		}
		else
		{
			int lenlog2Chunksize = numIndexes - arrayCount;

			int n = DecodeBytes( ref intervalIndexes, src, srcEnd, out int sizeOut, numIndexes, false, scratchCur, scratchEnd );
			if ( n < 0 || sizeOut != numIndexes ) return -1;
			src += n;

			n = DecodeBytes( ref intervalLenlog2, src, srcEnd, out sizeOut, lenlog2Chunksize, false, scratchCur, scratchEnd );
			if ( n < 0 || sizeOut != lenlog2Chunksize ) return -1;
			src += n;

			for ( int i = 0; i < lenlog2Chunksize; i++ )
				if ( M[intervalLenlog2 + i] > 16 ) return -1;
		}

		if ( scratchEnd - scratchCur < 4 ) return -1;
		scratchCur = (scratchCur + 3) & ~3;
		if ( scratchEnd - scratchCur < numLens * 4 ) return -1;
		var decodedIntervals = new uint[numLens + 1];

		int varbitsComplen = Q & 0x3FFF;
		if ( srcEnd - src < varbitsComplen ) return -1;

		int f = src;
		uint bitsF = 0;
		int bitposF = 24;

		int srcEndActual = src + varbitsComplen;

		int b = srcEndActual;
		uint bitsB = 0;
		int bitposB = 24;

		int ii;
		for ( ii = 0; ii + 2 <= numLens; ii += 2 )
		{
			bitsF |= U32BE( f ) >> (24 - bitposF);
			f += (bitposF + 7) >> 3;

			bitsB |= U32( b - 4 ) >> (24 - bitposB);
			b -= (bitposB + 7) >> 3;

			int numbitsF = M[intervalLenlog2 + ii];
			int numbitsB = M[intervalLenlog2 + ii + 1];

			bitsF = Rotl( bitsF | 1, numbitsF );
			bitposF += numbitsF - 8 * ((bitposF + 7) >> 3);

			bitsB = Rotl( bitsB | 1, numbitsB );
			bitposB += numbitsB - 8 * ((bitposB + 7) >> 3);

			uint valueF = bitsF & BitMasks[numbitsF];
			bitsF &= ~BitMasks[numbitsF];

			uint valueB = bitsB & BitMasks[numbitsB];
			bitsB &= ~BitMasks[numbitsB];

			decodedIntervals[ii] = valueF;
			decodedIntervals[ii + 1] = valueB;
		}

		// read final one since above loop reads 2
		if ( ii < numLens )
		{
			bitsF |= U32BE( f ) >> (24 - bitposF);
			int numbitsF = M[intervalLenlog2 + ii];
			bitsF = Rotl( bitsF | 1, numbitsF );
			decodedIntervals[ii] = bitsF & BitMasks[numbitsF];
		}

		if ( M[intervalIndexes + numIndexes - 1] != 0 ) return -1;

		int indi = 0, leni = 0, source;
		int incrementLeni = (Q & 0x8000) != 0 ? 1 : 0;

		for ( int arri = 0; arri < arrayCount; arri++ )
		{
			arrayData[arri] = dst;
			if ( indi >= numIndexes ) return -1;

			while ( (source = M[intervalIndexes + indi++]) != 0 )
			{
				if ( source > numArraysInFile ) return -1;
				if ( leni >= numLens ) return -1;
				int curLen = (int)decodedIntervals[leni++];
				int bytesLeft = entropyArraySize[source - 1];
				if ( curLen > bytesLeft || curLen > dstEnd - dst ) return -1;
				int blksrc = entropyArrayData[source - 1];
				entropyArraySize[source - 1] -= curLen;
				entropyArrayData[source - 1] += curLen;
				Buffer.BlockCopy( M, blksrc, M, dst, curLen );
				dst += curLen;
			}
			leni += incrementLeni;
			arrayLens[arri] = dst - arrayData[arri];
		}

		if ( indi != numIndexes || leni != numLens ) return -1;

		for ( int i = 0; i < numArraysInFile; i++ )
			if ( entropyArraySize[i] != 0 ) return -1;

		return srcEndActual - srcOrg;
	}

	// ---------------------------------------------------------------- RLE

	int DecodeRle( int src, int srcSize, int dst, int dstSize, int scratch, int scratchEnd )
	{
		if ( srcSize <= 1 )
		{
			if ( srcSize != 1 ) return -1;
			M.AsSpan( dst, dstSize ).Fill( M[src] );
			return 1;
		}
		int dstEnd = dst + dstSize;
		int cmdPtr = src + 1, cmdPtrEnd = src + srcSize;
		// Unpack the first X bytes of the command buffer?
		if ( M[src] != 0 )
		{
			int dstPtr = scratch;
			int n = DecodeBytes( ref dstPtr, src, src + srcSize, out int decSize, scratchEnd - scratch, true, scratch, scratchEnd );
			if ( n <= 0 ) return -1;
			int cmdLen = srcSize - n + decSize;
			if ( cmdLen > scratchEnd - scratch ) return -1;
			Buffer.BlockCopy( M, src + n, M, dstPtr + decSize, srcSize - n );
			cmdPtr = dstPtr;
			cmdPtrEnd = dstPtr + cmdLen;
		}

		byte rleByte = 0;

		while ( cmdPtr < cmdPtrEnd )
		{
			uint cmd = M[cmdPtrEnd - 1];
			if ( cmd - 1 >= 0x2f )
			{
				cmdPtrEnd--;
				uint bytesToCopy = ~cmd & 0xF;
				uint bytesToRle = cmd >> 4;
				if ( dstEnd - dst < bytesToCopy + bytesToRle || cmdPtrEnd - cmdPtr < bytesToCopy ) return -1;
				Buffer.BlockCopy( M, cmdPtr, M, dst, (int)bytesToCopy );
				cmdPtr += (int)bytesToCopy;
				dst += (int)bytesToCopy;
				M.AsSpan( dst, (int)bytesToRle ).Fill( rleByte );
				dst += (int)bytesToRle;
			}
			else if ( cmd >= 0x10 )
			{
				uint data = U16( cmdPtrEnd - 2 ) - 4096;
				cmdPtrEnd -= 2;
				uint bytesToCopy = data & 0x3F;
				uint bytesToRle = data >> 6;
				if ( dstEnd - dst < bytesToCopy + bytesToRle || cmdPtrEnd - cmdPtr < bytesToCopy ) return -1;
				Buffer.BlockCopy( M, cmdPtr, M, dst, (int)bytesToCopy );
				cmdPtr += (int)bytesToCopy;
				dst += (int)bytesToCopy;
				M.AsSpan( dst, (int)bytesToRle ).Fill( rleByte );
				dst += (int)bytesToRle;
			}
			else if ( cmd == 1 )
			{
				rleByte = M[cmdPtr++];
				cmdPtrEnd--;
			}
			else if ( cmd >= 9 )
			{
				uint bytesToRle = (U16( cmdPtrEnd - 2 ) - 0x8ff) * 128;
				cmdPtrEnd -= 2;
				if ( dstEnd - dst < bytesToRle ) return -1;
				M.AsSpan( dst, (int)bytesToRle ).Fill( rleByte );
				dst += (int)bytesToRle;
			}
			else
			{
				uint bytesToCopy = (U16( cmdPtrEnd - 2 ) - 511) * 64;
				cmdPtrEnd -= 2;
				if ( cmdPtrEnd - cmdPtr < bytesToCopy || dstEnd - dst < bytesToCopy ) return -1;
				Buffer.BlockCopy( M, cmdPtr, M, dst, (int)bytesToCopy );
				dst += (int)bytesToCopy;
				cmdPtr += (int)bytesToCopy;
			}
		}
		if ( cmdPtrEnd != cmdPtr ) return -1;
		if ( dst != dstEnd ) return -1;
		return srcSize;
	}

	// ---------------------------------------------------------------- tANS

	readonly byte[] _tansA = new byte[260];
	readonly uint[] _tansB = new uint[260];
	int _tansAUsed, _tansBUsed;
	readonly byte[] _rice = new byte[512 + 32];

	readonly uint[] _lutX = new uint[2048];
	readonly byte[] _lutBits = new byte[2048];
	readonly byte[] _lutSym = new byte[2048];
	readonly ushort[] _lutW = new ushort[2048];

	bool TansDecodeTable( ref BitReader bits, int lBits )
	{
		Refill( ref bits );
		if ( ReadBitNoRefill( ref bits ) != 0 )
		{
			int Q = ReadBitsNoRefill( ref bits, 3 );
			int numSymbols = ReadBitsNoRefill( ref bits, 8 ) + 1;
			if ( numSymbols < 2 ) return false;
			int fluff = ReadFluff( ref bits, numSymbols );
			int totalRiceValues = fluff + numSymbols;
			var rice = _rice;
			Array.Clear( rice );

			var br2 = new BitReader2
			{
				P = bits.P - (int)((uint)(24 - bits.BitPos + 7) >> 3),
				PEnd = bits.PEnd,
				BitPos = (uint)((bits.BitPos - 24) & 7)
			};

			if ( !DecodeGolombRiceLengths( rice, totalRiceValues, ref br2 ) ) return false;
			Array.Clear( rice, totalRiceValues, 16 );

			bits.BitPos = 24;
			bits.P = br2.P;
			bits.Bits = 0;
			Refill( ref bits );
			bits.Bits <<= (int)br2.BitPos;
			bits.BitPos += (int)br2.BitPos;

			fluff = HuffConvertToRanges( _rangeSym, _rangeNum, numSymbols, fluff, rice, numSymbols, ref bits );
			if ( fluff < 0 ) return false;

			Refill( ref bits );

			uint L = 1u << lBits;
			int curRice = 0;
			int average = 6;
			int somesum = 0;
			int aIdx = 0, bIdx = 0;

			for ( int ri = 0; ri < fluff; ri++ )
			{
				int symbol = _rangeSym[ri];
				int num = _rangeNum[ri];
				do
				{
					Refill( ref bits );

					int nextra = Q + rice[curRice++];
					if ( nextra > 15 ) return false;
					int v = ReadBitsNoRefillZero( ref bits, nextra ) + (1 << nextra) - (1 << Q);

					int averageDiv4 = average >> 2;
					int limit = 2 * averageDiv4;
					if ( v <= limit )
						v = averageDiv4 + (-(v & 1) ^ (int)((uint)v >> 1));
					if ( limit > v )
						limit = v;
					v += 1;
					average += limit - averageDiv4;
					_tansA[aIdx] = (byte)symbol;
					_tansB[bIdx] = (uint)((symbol << 16) + v);
					if ( v == 1 ) aIdx++;
					if ( v >= 2 ) bIdx++;
					somesum += v;
					symbol += 1;
				} while ( --num != 0 );
			}
			_tansAUsed = aIdx;
			_tansBUsed = bIdx;
			return somesum == L;
		}
		else
		{
			var seen = new bool[256];
			uint L = 1u << lBits;

			int count = ReadBitsNoRefill( ref bits, 3 ) + 1;

			int bitsPerSym = Bsr( (uint)lBits ) + 1;
			int maxDeltaBits = ReadBitsNoRefill( ref bits, bitsPerSym );

			if ( maxDeltaBits == 0 || maxDeltaBits > lBits ) return false;

			int aIdx = 0, bIdx = 0;
			int weight = 0;
			int totalWeights = 0;

			do
			{
				Refill( ref bits );

				int sym = ReadBitsNoRefill( ref bits, 8 );
				if ( seen[sym] ) return false;

				int delta = ReadBitsNoRefill( ref bits, maxDeltaBits );
				weight += delta;
				if ( weight == 0 ) return false;

				seen[sym] = true;
				if ( weight == 1 ) _tansA[aIdx++] = (byte)sym;
				else _tansB[bIdx++] = (uint)((sym << 16) + weight);

				totalWeights += weight;
			} while ( --count != 0 );

			Refill( ref bits );

			int lastSym = ReadBitsNoRefill( ref bits, 8 );
			if ( seen[lastSym] ) return false;

			if ( L - totalWeights < weight || L - totalWeights <= 1 ) return false;

			_tansB[bIdx++] = (uint)((lastSym << 16) + (L - totalWeights));

			_tansAUsed = aIdx;
			_tansBUsed = bIdx;

			Array.Sort( _tansA, 0, aIdx );
			Array.Sort( _tansB, 0, bIdx );
			return true;
		}
	}

	void TansInitLut( int lBits )
	{
		var pointers = new int[4];

		int L = 1 << lBits;
		int aUsed = _tansAUsed;

		uint slotsLeftToAlloc = (uint)(L - aUsed);

		uint sa = slotsLeftToAlloc >> 2;
		pointers[0] = 0;
		uint sb = sa + ((slotsLeftToAlloc & 3) > 0 ? 1u : 0u);
		pointers[1] = (int)sb;
		sb += sa + ((slotsLeftToAlloc & 3) > 1 ? 1u : 0u);
		pointers[2] = (int)sb;
		sb += sa + ((slotsLeftToAlloc & 3) > 2 ? 1u : 0u);
		pointers[3] = (int)sb;

		// Setup the single entries with weight=1
		for ( int i = 0; i < aUsed; i++ )
		{
			int e = (int)slotsLeftToAlloc + i;
			_lutW[e] = 0;
			_lutBits[e] = (byte)lBits;
			_lutX[e] = (1u << lBits) - 1;
			_lutSym[e] = _tansA[i];
		}

		// Setup the entries with weight >= 2
		int weightsSum = 0;
		for ( int i = 0; i < _tansBUsed; i++ )
		{
			int weight = (int)(_tansB[i] & 0xffff);
			int symbol = (int)(_tansB[i] >> 16);
			if ( weight > 4 )
			{
				int symBits = Bsr( (uint)weight );
				int Z = lBits - symBits;
				byte leSym = (byte)symbol;
				byte leBits = (byte)Z;
				uint leX = (1u << Z) - 1;
				ushort leW = (ushort)((L - 1) & (weight << Z));
				int whatToAdd = 1 << Z;
				int X = (1 << (symBits + 1)) - weight;

				for ( int j = 0; j < 4; j++ )
				{
					int dst = pointers[j];

					int Y = (weight + ((weightsSum - j - 1) & 3)) >> 2;
					if ( X >= Y )
					{
						for ( int n = Y; n != 0; n-- )
						{
							_lutSym[dst] = leSym; _lutBits[dst] = leBits; _lutX[dst] = leX; _lutW[dst] = leW;
							dst++;
							leW = (ushort)(leW + whatToAdd);
						}
						X -= Y;
					}
					else
					{
						for ( int n = X; n != 0; n-- )
						{
							_lutSym[dst] = leSym; _lutBits[dst] = leBits; _lutX[dst] = leX; _lutW[dst] = leW;
							dst++;
							leW = (ushort)(leW + whatToAdd);
						}
						Z--;

						whatToAdd >>= 1;
						leBits = (byte)Z;
						leW = 0;
						leX >>= 1;
						for ( int n = Y - X; n != 0; n-- )
						{
							_lutSym[dst] = leSym; _lutBits[dst] = leBits; _lutX[dst] = leX; _lutW[dst] = leW;
							dst++;
							leW = (ushort)(leW + whatToAdd);
						}
						X = weight;
					}
					pointers[j] = dst;
				}
			}
			else
			{
				uint bits = ((1u << weight) - 1) << (weightsSum & 3);
				bits |= bits >> 4;
				int n = weight, ww = weight;
				do
				{
					int idx = Bsf( bits );
					bits &= bits - 1;
					int dst = pointers[idx]++;
					_lutSym[dst] = (byte)symbol;
					int weightBits = Bsr( (uint)ww );
					_lutBits[dst] = (byte)(lBits - weightBits);
					_lutX[dst] = (1u << (lBits - weightBits)) - 1;
					_lutW[dst] = (ushort)((L - 1) & (ww++ << (lBits - weightBits)));
				} while ( --n != 0 );
			}
			weightsSum += weight;
		}
	}

	int DecodeTans( int src, int srcSize, int dst, int dstSize, int scratch, int scratchEnd )
	{
		if ( srcSize < 8 || dstSize < 5 ) return -1;

		int srcEnd = src + srcSize;

		var br = new BitReader { BitPos = 24, Bits = 0, P = src, PEnd = srcEnd };
		Refill( ref br );

		// reserved bit
		if ( ReadBitNoRefill( ref br ) != 0 ) return -1;

		int lBits = ReadBitsNoRefill( ref br, 2 ) + 8;

		if ( !TansDecodeTable( ref br, lBits ) ) return -1;

		src = br.P - (24 - br.BitPos) / 8;
		if ( src >= srcEnd ) return -1;

		uint lutSpaceRequired = (uint)(((8 << lBits) + 15) & ~15);
		if ( lutSpaceRequired > scratchEnd - scratch ) return -1;

		int pDst = dst;
		int pDstEnd = dst + dstSize - 5;

		TansInitLut( lBits );

		// Read out the initial state
		uint lMask = (1u << lBits) - 1;
		uint bitsF = U32( src );
		src += 4;
		uint bitsB = Bswap32( U32( srcEnd - 4 ) );
		srcEnd -= 4;
		int bitposF = 32, bitposB = 32;

		uint state0 = bitsF & lMask;
		uint state1 = bitsB & lMask;
		bitsF >>= lBits; bitposF -= lBits;
		bitsB >>= lBits; bitposB -= lBits;

		uint state2 = bitsF & lMask;
		uint state3 = bitsB & lMask;
		bitsF >>= lBits; bitposF -= lBits;
		bitsB >>= lBits; bitposB -= lBits;

		bitsF |= U32( src ) << bitposF;
		src += (31 - bitposF) >> 3;
		bitposF |= 24;

		uint state4 = bitsF & lMask;
		bitsF >>= lBits; bitposF -= lBits;

		int ptrF = src - (bitposF >> 3);
		bitposF &= 7;
		int ptrB = srcEnd + (bitposB >> 3);
		bitposB &= 7;

		if ( !TansDecode( pDst, pDstEnd, ptrF, ptrB, bitsF, bitsB, bitposF, bitposB, state0, state1, state2, state3, state4 ) ) return -1;

		return srcSize;
	}

	bool TansDecode( int dst, int dstEnd, int ptrF, int ptrB, uint bitsF, uint bitsB, int bitposF, int bitposB,
		uint state0, uint state1, uint state2, uint state3, uint state4 )
	{
		if ( ptrF > ptrB ) return false;

		if ( dst < dstEnd )
		{
			for (;;)
			{
				FwdBits( ref bitsF, ref ptrF, ref bitposF );
				if ( Round( ref state0, ref bitsF, ref bitposF, ref dst, dstEnd ) ) break;
				if ( Round( ref state1, ref bitsF, ref bitposF, ref dst, dstEnd ) ) break;
				FwdBits( ref bitsF, ref ptrF, ref bitposF );
				if ( Round( ref state2, ref bitsF, ref bitposF, ref dst, dstEnd ) ) break;
				if ( Round( ref state3, ref bitsF, ref bitposF, ref dst, dstEnd ) ) break;
				FwdBits( ref bitsF, ref ptrF, ref bitposF );
				if ( Round( ref state4, ref bitsF, ref bitposF, ref dst, dstEnd ) ) break;
				BwdBits( ref bitsB, ref ptrB, ref bitposB );
				if ( Round( ref state0, ref bitsB, ref bitposB, ref dst, dstEnd ) ) break;
				if ( Round( ref state1, ref bitsB, ref bitposB, ref dst, dstEnd ) ) break;
				BwdBits( ref bitsB, ref ptrB, ref bitposB );
				if ( Round( ref state2, ref bitsB, ref bitposB, ref dst, dstEnd ) ) break;
				if ( Round( ref state3, ref bitsB, ref bitposB, ref dst, dstEnd ) ) break;
				BwdBits( ref bitsB, ref ptrB, ref bitposB );
				if ( Round( ref state4, ref bitsB, ref bitposB, ref dst, dstEnd ) ) break;
			}
		}

		if ( ptrB - ptrF + (bitposF >> 3) + (bitposB >> 3) != 0 ) return false;

		uint statesOr = state0 | state1 | state2 | state3 | state4;
		if ( (statesOr & ~0xFFu) != 0 ) return false;

		M[dstEnd] = (byte)state0;
		M[dstEnd + 1] = (byte)state1;
		M[dstEnd + 2] = (byte)state2;
		M[dstEnd + 3] = (byte)state3;
		M[dstEnd + 4] = (byte)state4;
		return true;
	}

	void FwdBits( ref uint bits, ref int ptr, ref int bitpos )
	{
		bits |= U32( ptr ) << bitpos;
		ptr += (31 - bitpos) >> 3;
		bitpos |= 24;
	}

	void BwdBits( ref uint bits, ref int ptr, ref int bitpos )
	{
		bits |= Bswap32( U32( ptr - 4 ) ) << bitpos;
		ptr -= (31 - bitpos) >> 3;
		bitpos |= 24;
	}

	/// <summary>One tANS step. Returns true when the output is full (the original's "break").</summary>
	bool Round( ref uint state, ref uint bits, ref int bitpos, ref int dst, int dstEnd )
	{
		int e = (int)state;
		M[dst++] = _lutSym[e];
		int bx = _lutBits[e];
		bitpos -= bx;
		state = (bits & _lutX[e]) + _lutW[e];
		bits >>= bx;
		return dst >= dstEnd;
	}

	// ---------------------------------------------------------------- LZ tables

	bool UnpackOffsets( int src, int srcEnd, int packedOffsStream, int packedOffsStreamExtra, int packedOffsStreamSize,
		int multiDistScale, int packedLitlenStream, int packedLitlenStreamSize )
	{
		var bitsA = new BitReader { BitPos = 24, Bits = 0, P = src, PEnd = srcEnd };
		Refill( ref bitsA );

		var bitsB = new BitReader { BitPos = 24, Bits = 0, P = srcEnd, PEnd = src };
		RefillBackwards( ref bitsB );

		int n, i;
		int u32LenStreamSize;

		if ( bitsB.Bits < 0x2000 ) return false;
		n = 31 - Bsr( bitsB.Bits );
		bitsB.BitPos += n;
		bitsB.Bits <<= n;
		RefillBackwards( ref bitsB );
		n++;
		u32LenStreamSize = (int)(bitsB.Bits >> (32 - n)) - 1;
		bitsB.BitPos += n;
		bitsB.Bits <<= n;
		RefillBackwards( ref bitsB );

		int o = 0;
		int packedEnd = packedOffsStream + packedOffsStreamSize;
		if ( multiDistScale == 0 )
		{
			// Traditional way of coding offsets
			while ( packedOffsStream != packedEnd )
			{
				_offs[o++] = -(int)ReadDistance( ref bitsA, M[packedOffsStream++], false );
				if ( packedOffsStream == packedEnd ) break;
				_offs[o++] = -(int)ReadDistance( ref bitsB, M[packedOffsStream++], true );
			}
		}
		else
		{
			// New way of coding offsets
			while ( packedOffsStream != packedEnd )
			{
				uint cmd = M[packedOffsStream++];
				if ( (cmd >> 3) > 26 ) return false;
				uint offs = ((8 + (cmd & 7)) << (int)(cmd >> 3)) | ReadMoreThan24Bits( ref bitsA, (int)(cmd >> 3) );
				_offs[o++] = 8 - (int)offs;
				if ( packedOffsStream == packedEnd ) break;
				cmd = M[packedOffsStream++];
				if ( (cmd >> 3) > 26 ) return false;
				offs = ((8 + (cmd & 7)) << (int)(cmd >> 3)) | ReadMoreThan24BitsB( ref bitsB, (int)(cmd >> 3) );
				_offs[o++] = 8 - (int)offs;
			}
			if ( multiDistScale != 1 )
			{
				for ( int k = 0; k < o; k++ )
					_offs[k] = multiDistScale * _offs[k] - M[packedOffsStreamExtra + k];
			}
		}

		if ( u32LenStreamSize > 512 || u32LenStreamSize < 0 ) return false;
		var u32LenStream = new uint[u32LenStreamSize + 1];

		for ( i = 0; i + 1 < u32LenStreamSize; i += 2 )
		{
			if ( !ReadLength( ref bitsA, out u32LenStream[i], false ) ) return false;
			if ( !ReadLength( ref bitsB, out u32LenStream[i + 1], true ) ) return false;
		}
		if ( i < u32LenStreamSize )
		{
			if ( !ReadLength( ref bitsA, out u32LenStream[i], false ) ) return false;
		}

		bitsA.P -= (24 - bitsA.BitPos) >> 3;
		bitsB.P += (24 - bitsB.BitPos) >> 3;

		if ( bitsA.P != bitsB.P ) return false;

		int u = 0;
		for ( i = 0; i < packedLitlenStreamSize; i++ )
		{
			uint v = M[packedLitlenStream + i];
			if ( v == 255 ) v = u32LenStream[u++] + 255;
			_lens[i] = (int)(v + 3);
		}
		return u == u32LenStreamSize;
	}

	bool ReadLzTable( int mode, int src, int srcEnd, int dst, int dstSize, int offset, int scratch, int scratchEnd )
	{
		int n;

		if ( mode > 1 ) return false;
		if ( srcEnd - src < 13 ) return false;

		if ( offset == 0 )
		{
			Buffer.BlockCopy( M, src, M, dst, 8 );
			dst += 8;
			src += 8;
		}

		if ( (M[src] & 0x80) != 0 ) return false; // excess bytes not supported

		// Disable no copy optimization if source and dest overlap
		bool forceCopy = dst <= srcEnd && src <= dst + dstSize;

		// Decode lit stream, bounded by dst_size
		int outp = scratch;
		n = DecodeBytes( ref outp, src, srcEnd, out int decodeCount, Math.Min( scratchEnd - scratch, dstSize ), forceCopy, scratch, scratchEnd );
		if ( n < 0 ) return false;
		src += n;
		_litStream = outp;
		_litStreamSize = decodeCount;
		scratch += decodeCount;

		// Decode command stream, bounded by dst_size
		outp = scratch;
		n = DecodeBytes( ref outp, src, srcEnd, out decodeCount, Math.Min( scratchEnd - scratch, dstSize ), forceCopy, scratch, scratchEnd );
		if ( n < 0 ) return false;
		src += n;
		_cmdStream = outp;
		_cmdStreamSize = decodeCount;
		scratch += decodeCount;

		if ( srcEnd - src < 3 ) return false;

		int offsScaling = 0;
		int packedOffsStreamExtra = 0;
		int packedOffsStream;

		if ( (M[src] & 0x80) != 0 )
		{
			// uses the mode where distances are coded with 2 tables
			offsScaling = M[src] - 127;
			src++;

			packedOffsStream = scratch;
			n = DecodeBytes( ref packedOffsStream, src, srcEnd, out _offsSize, Math.Min( scratchEnd - scratch, _cmdStreamSize ), false, scratch, scratchEnd );
			if ( n < 0 ) return false;
			src += n;
			scratch += _offsSize;

			if ( offsScaling != 1 )
			{
				packedOffsStreamExtra = scratch;
				n = DecodeBytes( ref packedOffsStreamExtra, src, srcEnd, out decodeCount, Math.Min( scratchEnd - scratch, _offsSize ), false, scratch, scratchEnd );
				if ( n < 0 || decodeCount != _offsSize ) return false;
				src += n;
				scratch += decodeCount;
			}
		}
		else
		{
			// Decode packed offset stream, it's bounded by the command length.
			packedOffsStream = scratch;
			n = DecodeBytes( ref packedOffsStream, src, srcEnd, out _offsSize, Math.Min( scratchEnd - scratch, _cmdStreamSize ), false, scratch, scratchEnd );
			if ( n < 0 ) return false;
			src += n;
			scratch += _offsSize;
		}

		// Decode packed litlen stream. It's bounded by 1/4 of dst_size.
		int packedLenStream = scratch;
		n = DecodeBytes( ref packedLenStream, src, srcEnd, out _lensSize, Math.Min( scratchEnd - scratch, dstSize >> 2 ), false, scratch, scratchEnd );
		if ( n < 0 ) return false;
		src += n;
		scratch += _lensSize;

		// Reserve space for the final dist and len streams (they live in _offs / _lens here).
		scratch = (scratch + 15) & ~15;
		scratch += _offsSize * 4;
		scratch = (scratch + 15) & ~15;
		scratch += _lensSize * 4;
		if ( scratch + 64 > scratchEnd ) return false;
		if ( _offsSize > _offs.Length - 16 || _lensSize > _lens.Length - 16 ) return false;

		return UnpackOffsets( src, srcEnd, packedOffsStream, packedOffsStreamExtra, _offsSize, offsScaling, packedLenStream, _lensSize );
	}

	bool ProcessLzRuns( int mode, int dst, int dstSize, int offset )
	{
		int dstEnd = dst + dstSize;
		int start = dst + (offset == 0 ? 8 : 0);
		int dstStart = dst - offset;
		if ( mode == 1 ) return ProcessLzRunsCore( false, start, dstEnd, dstStart );
		if ( mode == 0 ) return ProcessLzRunsCore( true, start, dstEnd, dstStart );
		return false;
	}

	/// <summary>
	/// Stage 2: run the commands. Type 0 ("delta literals") adds each literal to the byte at
	/// the last match offset; type 1 copies literals as-is.
	/// </summary>
	bool ProcessLzRunsCore( bool deltaLiterals, int dst, int dstEnd, int dstStart )
	{
		int cmd = _cmdStream, cmdEnd = _cmdStream + _cmdStreamSize;
		int lenIdx = 0, lenEnd = _lensSize;
		int lit = _litStream, litEnd = _litStream + _litStreamSize;
		int offsIdx = 0, offsEnd = _offsSize;
		Span<int> recentOffs = stackalloc int[7];
		recentOffs[3] = -8;
		recentOffs[4] = -8;
		recentOffs[5] = -8;
		int lastOffset = -8;

		while ( cmd < cmdEnd )
		{
			uint f = M[cmd++];
			uint litlen = f & 3;
			int offsIndex = (int)(f >> 6);
			uint matchlen = (f >> 2) & 0xF;

			if ( litlen == 3 )
			{
				litlen = (uint)_lens[lenIdx];
				lenIdx++;
			}
			recentOffs[6] = _offs[offsIdx];

			if ( deltaLiterals )
			{
				for ( int i = 0; i < litlen; i++ )
					M[dst + i] = (byte)(M[lit + i] + M[dst + i + lastOffset]);
			}
			else
			{
				Buffer.BlockCopy( M, lit, M, dst, (int)litlen );
			}
			dst += (int)litlen;
			lit += (int)litlen;

			int offset = recentOffs[offsIndex + 3];
			recentOffs[offsIndex + 3] = recentOffs[offsIndex + 2];
			recentOffs[offsIndex + 2] = recentOffs[offsIndex + 1];
			recentOffs[offsIndex + 1] = recentOffs[offsIndex + 0];
			recentOffs[3] = offset;
			lastOffset = offset;

			offsIdx += ((offsIndex + 1) & 4) >> 2;

			if ( (ulong)(long)offset < (ulong)(long)(dstStart - dst) ) return false; // offset out of bounds

			int copyfrom = dst + offset;
			if ( matchlen != 15 )
			{
				Copy( dst, copyfrom, (int)matchlen + 2 );
				dst += (int)matchlen + 2;
			}
			else
			{
				matchlen = (uint)(14 + _lens[lenIdx++]);
				if ( matchlen > (uint)(dstEnd - dst) ) return false; // copy length out of bounds
				Copy( dst, copyfrom, (int)matchlen );
				dst += (int)matchlen;
			}
		}

		// check for incorrect input
		if ( offsIdx != offsEnd || lenIdx != lenEnd ) return false;

		int finalLen = dstEnd - dst;
		if ( finalLen != litEnd - lit ) return false;

		if ( deltaLiterals )
		{
			for ( int i = 0; i < finalLen; i++ )
				M[dst + i] = (byte)(M[lit + i] + M[dst + i + lastOffset]);
		}
		else
		{
			Buffer.BlockCopy( M, lit, M, dst, finalLen );
		}
		return true;
	}
}
