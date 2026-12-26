namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private int textFormInvocations;
    private sealed record TextFormDefinition(TextMatrix Matrix, Dictionary? Resources,
        double Left, double Bottom, double Right, double Top, bool Transparency = false, bool Pattern = false, bool Uncolored = false,
        string? OptionalMembership = null,Value? GroupDefinition=null);

    private bool ReadTextXObjectKind(Dictionary dictionary, long origin)
    {
        budget.Work(3,origin);
        if (TryGet(dictionary, "PatternType", out var patternType))
        { if (ResolveTextValue(patternType) is not Number { Integer: 1 }) throw budget.Malformed(origin); return false; }
        if (TryGet(dictionary,"Type",out var type) && (type is not Name typeName || !Matches(typeName.Bytes,"XObject")))
            throw type is Name ? UnsupportedText(origin) : budget.Malformed(origin);
        if (!TryGet(dictionary,"Subtype",out var subtype) || subtype is not Name name) throw budget.Malformed(origin);
        if (Matches(name.Bytes,"Form")) return false;
        if (Matches(name.Bytes,"Image")) return true;
        throw UnsupportedText(origin);
    }

    private TextFormDefinition ReadTextFormDefinition(Dictionary dictionary, long origin, Reference? identity = null)
    {
        AdmitSourceStructureObjectParent(dictionary,identity);
        var structureAdmission=AdmitSourceStructureStreamParent(dictionary,identity,false);
        if(!structureAdmission.IsCompleted)throw new InvalidOperationException("Synchronous structure stream admission suspended.");
        structureAdmission.GetAwaiter().GetResult();
        if (TryGet(dictionary, "PatternType", out _))
        {
            var pattern = ReadPatternTilingHeader(dictionary, origin);
            _ = ReadTextResources(pattern.Resources); importCopier?.AdmitFonts(pattern.Resources);
            var patternBox = (Array)ResolveTextValue(Required(dictionary, "BBox"));
            return new(pattern.Matrix, pattern.Resources, Scalar(patternBox.Items[0]), Scalar(patternBox.Items[1]),
                Scalar(patternBox.Items[2]), Scalar(patternBox.Items[3]), false, true, pattern.Uncolored);
        }
        if (TryGet(dictionary,"FormType",out var formType))
        {
            if (formType is not Number { Integer: { } value }) throw budget.Malformed(origin);
            if (value != 1) throw UnsupportedText(origin);
        }
        if (!TryGet(dictionary,"BBox",out var boxValue) || ResolveTextValue(boxValue) is not Array { Items.Count:4 } box) throw budget.Malformed(origin);
        var left = Scalar(box.Items[0]); var bottom = Scalar(box.Items[1]);
        var right = Scalar(box.Items[2]); var top = Scalar(box.Items[3]);
        if (right < left || top < bottom) throw budget.Malformed(origin);
        var matrix = TextMatrix.Identity;
        if (TryGet(dictionary,"Matrix",out var matrixValue))
        {
            if (ResolveTextValue(matrixValue) is not Array { Items.Count:6 } values) throw budget.Malformed(origin);
            matrix = new(Scalar(values.Items[0]),Scalar(values.Items[1]),Scalar(values.Items[2]),
                Scalar(values.Items[3]),Scalar(values.Items[4]),Scalar(values.Items[5]));
        }
        Dictionary? resources = null;
        if (TryGet(dictionary,"Resources",out var resourceValue)) resources = ReadTextResources(resourceValue)
            ?? RequireDictionary(ResolveTextValue(resourceValue));
        importCopier?.AdmitFonts(resources);
        var transparency = TryGet(dictionary, "Group", out var group) && ReadTransparencyGroup(group, origin, IsParentlessMaskGroup(identity, origin));
        if (transparency) AdmitTransparencyDefinition(identity ?? currentTransparencyResource?.Identity ?? throw budget.Malformed(origin), 1, origin);
        string? membership = TryGet(dictionary, "OC", out var optional) && ResolveOptionalValue(optional, origin) is not Null
            ? ReadSourceOptionalMembership(optional, origin) : null;
        return new(matrix,resources,left,bottom,right,top,transparency, OptionalMembership: membership,GroupDefinition:transparency?group:null);

        double Scalar(Value value)
        {
            budget.Work(1,origin);
            return ResolveTextValue(value) is Number number ? number.Real : throw budget.Malformed(origin);
        }
    }

    private Reference FindTextForm(Name name, long origin)
    {
        DebitLiveTextDecoders();
        if (textResources is null || !TryGet(textResources,"XObject",out var value)) throw budget.Malformed(origin);
        var objects = RequireDictionary(ResolveTextValue(value));
        budget.Work(1,origin);
        if (!objects.Items.TryGetValue(name.Bytes,out var item) || item is not Reference reference) throw budget.Malformed(origin);
        var candidate = ReadImportObject(reference);
        if (!candidate.Stream || candidate.Value is not Dictionary header || TryGet(header, "PatternType", out _)) throw budget.Malformed(origin);
        return reference;
    }

    private sealed class TextFormCursor(BlankPageParser owner, ContentLease lease)
        : DecodedVectorTokenCursor(owner.budget,lease.Start)
    {
        private int cached = -2;
        internal override long SourceDecodedPosition=>lease.SourceDecodedPosition;
        internal override long Accepted => lease.Cursor?.Accepted ?? 0;
        internal override long DebitAccepted() => lease.Cursor?.DebitAccepted() ?? 0;
        internal override void SetLifetimeAllowance(long allowance) => lease.Cursor?.SetLifetimeAllowance(allowance);
        internal override (long? Object,int? Generation,long Anchor) Provenance => (lease.Reference.Object,lease.Reference.Generation,lease.Start);
        protected override int Peek() => cached == -2 ? cached = lease.ReadByte() : cached;
        protected override int Take() { var result = Peek(); if (result >= 0) cached = -2; return result; }
    }

    private sealed class TextFormFrame
    {
        internal required Reference Identity;
        internal PdfRedactionImageFormInvocation? ParentRedactionFormInvocation;
        internal required TextGraphics Graphics;
        internal required TextMatrix Matrix, LineMatrix;
        internal required int ParentBaseDepth;
        internal int ParentCompatibilityDepth;
        internal required bool ParentPath, ParentClip;
        internal bool MaskSource, ParentInside, TransparencyGroup, ParentUncolored, ParentUncoloredMask;
        internal bool ParentOptionalVisible;
        internal required Dictionary? Resources;
        internal required ForwardObjectCursor? ParentCursor;
        internal required LiveTextDecoder? ParentDecoder;
        internal ContentLease? Lease;
        internal TextFormCursor? Cursor;
    }

    private void CloseTextForm(TextFormFrame frame, Exception? primary, bool seal)
    {
        objectCursor = frame.ParentCursor; liveTextDecoder = frame.ParentDecoder;
        textResources = frame.Resources;
        ContentLease? lease = frame.Lease;
        frame.Lease = null; frame.Cursor = null;
        try { lease?.Close(primary,seal); if (seal) MarkTransparencyResourceValidated(frame.Identity, 0); }
        finally
        {
            lease = null;
            RefreshLiveTextAllowances();
            budget.ReleaseStorage(4096+512);
        }
    }
}
