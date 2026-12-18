#include "sbox/pass.slangh"

Mode( Forward );
#include "sbox/common_features.slangh"

Feature( F_TRANSLUCENT, 0..1, "Translucent" );

#include "sbox/shared.slangh"

#define CUSTOM_MATERIAL_INPUTS

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"

	float4 vColor : COLOR0 < Semantic( Color ); >;
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
};

#if ( PROGRAM == VFX_PROGRAM_VS )
#include "sbox/vertex.slangh"

[shader( "vertex" )] PixelInput MainVs( VertexInput v )
{
	PixelInput i = ProcessVertex( v );
	i.vVertexColor = v.vColor;
	return FinalizeVertex( i );
}

#endif

#if ( PROGRAM == VFX_PROGRAM_PS )
#include "sbox/pixel.slangh"

StaticCombo( S_TRANSLUCENT_LAYER, F_TRANSLUCENT, Sys( ALL ) );

#if S_TRANSLUCENT_LAYER
	BoolAttribute( translucent, true );
#endif

DynamicCombo( D_ADDITIVE, 0..1, Sys( ALL ) );
DynamicCombo( D_GAMMA_SPACE, 0..1, Sys( ALL ) );

#if D_GAMMA_SPACE
	RenderState( SrcBlendAlpha, ZERO );
	RenderState( DstBlendAlpha, ONE );
#endif

RenderState( BlendEnable, true );
RenderState( CullMode, NONE );

#if D_ADDITIVE
	RenderState( SrcBlend, ONE );
	RenderState( DstBlend, ONE );
	RenderState( DepthWriteEnable, false );
#else
	RenderState( SrcBlend, SRC_ALPHA );
	RenderState( DstBlend, INV_SRC_ALPHA );
#endif

SamplerState g_sColorSampler < Filter( Bilinear ); AddressU( WRAP ); AddressV( WRAP ); >;

CreateInputTexture2D( Color, Linear, 8, "None", "_color", ",0/,0/0", Default4( 1.00, 1.00, 1.00, 1.00 ) );
Texture2D g_tColor < Channel( RGBA, Box( Color ), Linear ); OutputFormat( RGBA8888 ); SrgbRead( false ); >;

float4 Output( float3 color, float alpha )
{
	#if D_GAMMA_SPACE
		return float4( color, alpha );
	#else
		return float4( SrgbGammaToLinear( color ), alpha );
	#endif
}

[shader( "pixel" )] float4 MainPs( PixelInput i ) : SV_Target0
{
	float4 color = Tex2DS( g_tColor, g_sColorSampler, i.vTextureCoords.xy ) * i.vVertexColor;

	#if !D_ADDITIVE
		if ( color.a == 0.0 )
			discard;
	#endif

	return Output( color.rgb, color.a );
}

#endif

