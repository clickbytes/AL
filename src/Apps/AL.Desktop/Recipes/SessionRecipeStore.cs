using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.Desktop;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false, MaxDepth = 48)]
[JsonSerializable(typeof(SessionRecipe))]
internal sealed partial class SessionRecipeJson : JsonSerializerContext;

/// <summary>One protected file per recipe. Neither the file name nor a staging file contains user-entered text.</summary>
internal sealed class SessionRecipeStore(string directory)
{
    private const int MaxBytes = 2 * 1024 * 1024;

    internal static SessionRecipeStore Open() => new(DesktopDataFolder.Resolve("Recipes", "AL-recipe-tests",
        "The recipe folder is unavailable.", out _));

    private string Entry(string name) => Path.Combine(directory,
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name.ToUpperInvariant()))) + ".recipe");

    internal void Save(SessionRecipe recipe)
    {
        recipe.Validate();
        var plain = JsonSerializer.SerializeToUtf8Bytes(recipe, SessionRecipeJson.Default.SessionRecipe);
        byte[] data;
        try { data = ArchiveProtection.Transform(plain, true); }
        finally { CryptographicOperations.ZeroMemory(plain); }
        if (data.Length > MaxBytes) throw new InvalidDataException("This recipe is too large.");
        Directory.CreateDirectory(directory);
        var target = Entry(recipe.Name);
        var temp = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                file.Write(data);
            File.Move(temp, target);
        }
        catch (IOException) when (File.Exists(target))
        {
            throw new InvalidDataException("A recipe with that name already exists. Choose another name.");
        }
        finally { File.Delete(temp); }
    }

    internal (SessionRecipe[] Items, int Unavailable) List()
    {
        if (!Directory.Exists(directory)) return ([], 0);
        var result = new List<SessionRecipe>();
        var unavailable = 0;
        foreach (var path in Directory.EnumerateFiles(directory, "*.recipe"))
        {
            try { result.Add(Read(path)); }
            catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException
                or CryptographicException or JsonException or NotSupportedException)
            {
                unavailable++;
            }
        }
        return (result.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray(), unavailable);
    }

    private SessionRecipe Read(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length is <= 0 or > MaxBytes) throw new InvalidDataException("Invalid recipe size.");
        var data = new byte[(int)file.Length];
        file.ReadExactly(data);
        var plain = ArchiveProtection.Transform(data, false);
        try
        {
            var recipe = JsonSerializer.Deserialize(plain, SessionRecipeJson.Default.SessionRecipe)
                ?? throw new InvalidDataException("Empty recipe.");
            recipe.Validate();
            if (!string.Equals(path, Entry(recipe.Name), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Wrong recipe name.");
            return recipe;
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}
