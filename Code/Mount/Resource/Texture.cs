using Sandbox.Mounting;

namespace GoldSrcMount;

class DecalTextureLoader( Wad wad, string lumpName ) : ResourceLoader<HalfLifeMount>
{
	protected override object Load()
	{
		var mipTex = new MipTex( wad.GetLumpData( lumpName ) );
		return mipTex.HasPixels ? mipTex.CreateDecalTexture() : null;
	}
}

class PicTextureLoader( Wad wad, string lumpName ) : ResourceLoader<HalfLifeMount>
{
	private const byte TransparentIndex = 255;

	protected override object Load() => Create( wad.GetLumpData( lumpName ) );

	public static Texture Create( byte[] data )
	{
		var width = System.BitConverter.ToInt32( data, 0 );
		var height = System.BitConverter.ToInt32( data, 4 );
		var palette = 8 + (width * height) + 2;
		var pixels = new byte[width * height * 4];

		for ( var i = 0; i < width * height; i++ )
		{
			var index = data[8 + i];

			if ( index == TransparentIndex )
				continue;

			pixels[(i * 4) + 0] = data[palette + (index * 3) + 0];
			pixels[(i * 4) + 1] = data[palette + (index * 3) + 1];
			pixels[(i * 4) + 2] = data[palette + (index * 3) + 2];
			pixels[(i * 4) + 3] = 255;
		}

		TextureUpload.ApplyGamma( pixels, width, height, TextureType.Alpha );

		return Texture.Create( width, height )
			.WithData( pixels )
			.Finish();
	}
}

class TgaTextureLoader( string filePath ) : ResourceLoader<HalfLifeMount>
{
	private const int HeaderSize = 18;
	private const int TypeRgb = 2;
	private const int TypeRgbRle = 10;
	private const int MaxBufferSize = 0x100000;

	protected override object Load() => Create( Host.ReadFile( filePath ) );

	public static Texture Create( byte[] data )
	{
		var (pixels, width, height) = Decode( data );
		if ( pixels is null )
			return null;

		return Texture.Create( width, height )
			.WithData( pixels )
			.Finish();
	}

	public static (byte[] Pixels, int Width, int Height) Decode( byte[] data )
	{
		if ( data.Length < HeaderSize + 2 )
			return default;

		var type = data[2];
		var width = data[12] | (data[13] << 8);
		var height = data[14] | (data[15] << 8);
		var bits = data[16];

		if ( (type != TypeRgb && type != TypeRgbRle) || data[1] != 0 || (bits != 32 && bits != 24) || width == 0 || height == 0 )
			return default;

		if ( width * height * 4 > MaxBufferSize )
			return default;

		var bytes = bits / 8;
		var pixels = new byte[width * height * 4];
		var source = HeaderSize + data[0];
		var row = height - 1;
		var column = 0;

		void Write( int offset )
		{
			var target = ((row * width) + column) * 4;

			pixels[target + 0] = data[offset + 2];
			pixels[target + 1] = data[offset + 1];
			pixels[target + 2] = data[offset + 0];
			pixels[target + 3] = bytes == 4 ? data[offset + 3] : (byte)255;

			if ( ++column == width )
			{
				column = 0;
				row--;
			}
		}

		if ( type == TypeRgb )
		{
			if ( source + (width * height * bytes) > data.Length )
				return default;

			for ( var i = 0; i < width * height; i++, source += bytes )
				Write( source );
		}
		else
		{
			while ( row >= 0 && source < data.Length )
			{
				var header = data[source++];
				var count = (header & 0x7f) + 1;

				if ( (header & 0x80) != 0 )
				{
					for ( var i = 0; i < count && row >= 0; i++ )
						Write( source );

					source += bytes;
				}
				else
				{
					for ( var i = 0; i < count && row >= 0; i++, source += bytes )
						Write( source );
				}
			}
		}

		return (pixels, width, height);
	}
}

class WadTextureLoader( Wad wad, string lumpName ) : ResourceLoader<HalfLifeMount>
{
	protected override object Load()
	{
		var mipTex = new MipTex( wad.GetLumpData( lumpName ) );
		if ( !mipTex.HasPixels )
			return null;

		var pixels = mipTex.GetPixels();

		TextureUpload.ApplyGamma( pixels, mipTex.Width, mipTex.Height, mipTex.IsTransparent ? TextureType.Alpha : TextureType.Opaque );

		return TextureUpload.CreateTexture( pixels, mipTex.Width, mipTex.Height );
	}
}
