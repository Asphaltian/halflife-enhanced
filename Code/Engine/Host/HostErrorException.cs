using System;

namespace GoldSrc;

public sealed class HostErrorException( string message ) : Exception( message );
