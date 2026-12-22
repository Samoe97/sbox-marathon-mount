var F = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
var asm = typeof( Marathon.MarathonWeapon ).Assembly; var mt = asm.GetType( "Marathon.MarathonMount" ); var mount = mt.GetProperty( "Current", F ).GetValue( null );
var packages = (Dictionary<ushort, Marathon.Tiger.TigerPackage>)mt.GetProperty( "Packages", F ).GetValue( mount ); var hash64 = (Dictionary<ulong, uint>)mt.GetProperty( "Hash64", F ).GetValue( mount );
(int Type, int SubType) TagKind( uint t ) { var (p, i) = Marathon.Tiger.TigerPackage.SplitTagHash( t ); return packages.TryGetValue( p, out var k ) && i < k.Entries.Length ? (k.Entries[i].Type, k.Entries[i].SubType) : (0, 0); }
byte[] ReadTag( uint t ) { var (p, i) = Marathon.Tiger.TigerPackage.SplitTagHash( t ); return packages.TryGetValue( p, out var k ) && i < k.Entries.Length ? k.ReadEntry( i ) : null; }
