namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityReadSample
{
    internal static byte[] ImportSource(string recipe,int permissionWord,CancellationToken token)
    {
        if(recipe is not ("user" or "object-stream" or "import-font-image" or "import-navigation"
            or "mixed-crypt-aes" or "mixed-crypt-identity" or "mixed-identity-streams"
            or "mixed-content-array" or "mixed-eff-aes" or "mixed-eff-identity" or "r5-user"))
            throw new ArgumentOutOfRangeException(nameof(recipe));
        if(permissionWord is not (-4 or -8 or -20 or -1036 or -12 or -36 or -44 or -260 or -292 or -300 or -516 or -2052))
            throw new ArgumentOutOfRangeException(nameof(permissionWord));
        return Source(recipe,token,permissionWord);
    }
}
