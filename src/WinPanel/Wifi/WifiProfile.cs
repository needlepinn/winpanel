using System.Xml.Linq;

namespace WinPanel.Wifi;

/// <summary>Writes the settings that Windows saves for a Wi-Fi network.</summary>
internal static class WifiProfile
{
    private static readonly XNamespace Ns = "http://www.microsoft.com/networking/WLAN/profile/v1";

    public static string Create(string profileName, WifiNetwork network, string? password)
    {
        var security = new XElement(Ns + "security",
            new XElement(Ns + "authEncryption",
                new XElement(Ns + "authentication", Authentication(network.AuthAlgorithm)),
                new XElement(Ns + "encryption", Encryption(network)),
                new XElement(Ns + "useOneX", "false")));
        if (password is not null)
        {
            security.Add(new XElement(Ns + "sharedKey",
                new XElement(Ns + "keyType", password.Length == 64 ? "networkKey" : "passPhrase"),
                new XElement(Ns + "protected", "false"), // Windows encrypts it when it saves the profile
                new XElement(Ns + "keyMaterial", password)));
        }

        return new XElement(Ns + "WLANProfile",
            new XElement(Ns + "name", profileName),
            new XElement(Ns + "SSIDConfig",
                new XElement(Ns + "SSID",
                    new XElement(Ns + "hex", Convert.ToHexString(network.SsidBytes)),
                    new XElement(Ns + "name", network.Name))),
            new XElement(Ns + "connectionType", "ESS"),
            new XElement(Ns + "connectionMode", "auto"),
            new XElement(Ns + "MSM", security)).ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>Returns what is wrong with a password before it is tried, or null.</summary>
    public static string? FindPasswordProblem(string password) => password.Length switch
    {
        < 8 => "The password has at least 8 characters.",
        64 when password.All(char.IsAsciiHexDigit) => null,
        > 63 => "The password has at most 63 characters.",
        _ => null,
    };

    private static string Authentication(int algorithm) => algorithm switch
    {
        WifiAlgorithms.Wpa => "WPAPSK",
        WifiAlgorithms.Wpa2 => "WPA2PSK",
        WifiAlgorithms.Wpa3 => "WPA3SAE",
        WifiAlgorithms.EnhancedOpen => "OWE",
        _ => "open",
    };

    private static string Encryption(WifiNetwork network) => network.CipherAlgorithm switch
    {
        0 => "none",
        2 => "TKIP",
        9 => "GCMP256",
        _ => "AES",
    };
}
