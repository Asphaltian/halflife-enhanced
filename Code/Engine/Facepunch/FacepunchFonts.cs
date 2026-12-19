using System;
using GoldSrc.TrueType;

namespace GoldSrc.Facepunch;

public static class FacepunchFonts
{
	private const int CharCount = 256;
	private const int HeaderSize = 18;
	private const int RunLengthTrueColor = 10;
	private const int BitsPerPixel = 32;
	private const int MaxRun = 128;
	private const byte RunPacket = 0x80;

	public static byte[] CreateSheet( string fileName )
	{
		if ( Server.ReadMetadata( fileName ) is not { } metadata )
			return null;

		var position = 0;
		var file = Common.Parse( metadata, ref position );
		var tall = Common.Atoi( Common.Parse( metadata, ref position ) );

		return CreateSheet( new TrueTypeFont( FileSystem.Mounted.ReadAllBytes( $"fonts/{file}.ttf" ).ToArray() ), tall );
	}

	public static byte[] CreateSheet( TrueTypeFont font, int tall )
	{
		font.SelectHeight( tall, out var pixelsPerEm, out var ascent, out var height );
		font.SetSize( pixelsPerEm );

		var glyphs = new GlyphBitmap[CharCount];
		var cell = 0;

		for ( var ch = 0; ch < CharCount; ch++ )
		{
			glyphs[ch] = font.RenderAnsi( (byte)ch );
			cell = Math.Max( cell, glyphs[ch].Advance + 1 );
		}

		var wide = cell * CharCount;
		var mask = new bool[wide * height];

		for ( var ch = 0; ch < CharCount; ch++ )
		{
			var glyph = glyphs[ch];

			for ( var row = 0; row < glyph.Rows; row++ )
			{
				var y = ascent - glyph.Top + row;

				if ( y < 0 || y >= height )
					continue;

				for ( var column = 0; column < glyph.Width; column++ )
				{
					var x = glyph.Left + 1 + column;

					if ( x > 0 && x < cell )
						mask[(y * wide) + (ch * cell) + x] |= glyph.Pixels[(row * glyph.Width) + column];
				}
			}
		}

		return Encode( mask, wide, height );
	}

	private static byte[] Encode( bool[] mask, int wide, int tall )
	{
		var file = new List<byte>( new byte[HeaderSize] )
		{
			[2] = RunLengthTrueColor,
			[12] = (byte)wide,
			[13] = (byte)(wide >> 8),
			[14] = (byte)tall,
			[15] = (byte)(tall >> 8),
			[16] = BitsPerPixel
		};

		for ( var y = tall - 1; y >= 0; y-- )
		{
			for ( var x = 0; x < wide; )
			{
				var value = mask[(y * wide) + x];
				var run = 1;

				while ( run < MaxRun && x + run < wide && mask[(y * wide) + x + run] == value )
					run++;

				var level = value ? byte.MaxValue : (byte)0;

				file.Add( (byte)(RunPacket | (run - 1)) );
				file.AddRange( [level, level, level, level] );
				x += run;
			}
		}

		return [.. file];
	}
}
