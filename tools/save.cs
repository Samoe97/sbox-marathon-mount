var F = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance; var o = new List<string>();
var P = typeof( Scene ).Assembly.GetType( "Sandbox.Project" ); var c = P.GetProperty( "Compiler", F ).GetValue( P.GetProperty( "Current", F ).GetValue( null ) ); var outp = c.GetType().GetProperty( "Output", F ).GetValue( c );
var b = (byte[])outp.GetType().GetProperty( "AssemblyData", F ).GetValue( outp ); System.IO.File.WriteAllBytes( "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/build/Marathon/package.local.marathon.dll", b );
o.Add( System.Reflection.AssemblyName.GetAssemblyName( "C:/Users/samoe/Documents/Code/s&box/mounts/marathon/build/Marathon/package.local.marathon.dll" ).FullName );
o.Add( string.Join( " ", typeof( Marathon.MarathonWeapon ).Assembly.GetReferencedAssemblies().Select( a => a.Name ) ) );
return string.Join( "\n", o );
