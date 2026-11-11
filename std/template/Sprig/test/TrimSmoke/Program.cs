using Neotales.GoTemplate;
using Neotales.Sprig;

var options = SprigFunctions.CreateRenderOptions();
var empty = TemplateValue.Map([]);
var bcrypt = Template.Parse("{{ bcrypt \"password\" }}").Render(empty, options);
if (!bcrypt.StartsWith("$2", StringComparison.Ordinal))
{
    throw new InvalidOperationException("Sprig trim smoke bcrypt failed.");
}

var digest = Template.Parse("{{ sha256sum \"abc\" }}").Render(empty, options);
if (digest != "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")
{
    throw new InvalidOperationException("Sprig trim smoke sha256sum failed.");
}

var compare = Template.Parse("{{ semverCompare \"^1.2.0\" \"1.2.3\" }}")
    .Render(empty, options);
if (compare != "true")
{
    throw new InvalidOperationException("Sprig trim smoke semver failed.");
}

var pem = Template.Parse("{{ genPrivateKey \"ed25519\" }}").Render(empty, options);
if (!pem.Contains("BEGIN PRIVATE KEY", StringComparison.Ordinal))
{
    throw new InvalidOperationException("Sprig trim smoke Ed25519 key failed.");
}

Console.WriteLine("sprig-trim-smoke-ok");
