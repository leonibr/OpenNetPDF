namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed record TransparencyResourceScope(Dictionary Dictionary, Value Owner, TransparencyResourceScope? Next);
    private sealed record DirectTransparencyIdentity(Value Owner, byte[] Name) : Value;
    private TransparencyResourceScope? transparencyResourceScopes;

    private void BindTransparencyResourceScope(Dictionary dictionary, Value source)
    {
        for (var scope = transparencyResourceScopes; scope is not null; scope = scope.Next)
        { budget.Work(1); if (ReferenceEquals(scope.Dictionary, dictionary)) return; }
        var identity = source is Reference ? source : currentTransparencyResource?.Identity ?? (Value)dictionary;
        budget.Check(); budget.Storage(256); budget.Work(1);
        transparencyResourceScopes = new(dictionary, identity, transparencyResourceScopes);
    }

    private Value TransparencyStateIdentity(Value raw, Dictionary resources, byte[] name, long origin, Value? collectionIdentity = null)
    {
        if (raw is Reference) return raw;
        Value owner = resources;
        for (var scope = transparencyResourceScopes; scope is not null; scope = scope.Next)
        { budget.Work(1, origin); if (ReferenceEquals(scope.Dictionary, resources)) { owner = scope.Owner; break; } }
        if (collectionIdentity is Reference) owner = collectionIdentity;
        for (var definition = admittedTransparency; definition is not null; definition = definition.Next)
        {
            budget.Work(1, origin);
            if (definition.Kind != 0 || definition.Identity is not DirectTransparencyIdentity direct) continue;
            if (!SameTransparencyOwner(owner, direct.Owner) || name.Length != direct.Name.Length) continue;
            var same = true;
            for (var i = 0; i < name.Length; i++) { budget.Work(1, origin); if (name[i] != direct.Name[i]) { same = false; break; } }
            if (same) return direct;
        }
        budget.Check(); budget.Storage(256, origin); budget.Work(1, origin);
        return new DirectTransparencyIdentity(owner, name);
    }

    private static bool SameTransparencyOwner(Value left, Value right)
        => ReferenceEquals(left, right) || left is Reference a && right is Reference b && a == b;
}
