using System.Text;
using Tokpal;

// Raw streams keep UTF-8 intact without changing the user's console code page.
var stdin = new Lazy<string>(() =>
{
    using var reader = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
    return reader.ReadToEnd();
});
using var stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
using var stderr = new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false));
return new App(Store.Default(), ClaudeSettings.Default(), () => stdin.Value, stdout, stderr,
    Environment.GetEnvironmentVariable).Run(args);
