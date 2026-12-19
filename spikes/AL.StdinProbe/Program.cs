// Observe only the controlled public JSON fixture from Test-Standalone.ps1.
if (!Console.IsInputRedirected || args is not ["--fixture"]) return 2;
using var input = Console.OpenStandardInput();
byte[] bytes = new byte[128];
int size = input.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
if (size == bytes.Length) return 3;
Console.WriteLine($"cp={Console.InputEncoding.CodePage} hex={Convert.ToHexString(bytes.AsSpan(0, size))}");
return 0;
