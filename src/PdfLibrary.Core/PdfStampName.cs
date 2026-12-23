namespace PdfLibrary;

public enum PdfStampName
{
    Approved, Experimental, NotApproved, AsIs, Expired, NotForPublicRelease,
    Confidential, Final, Sold, Departmental, ForComment, TopSecret, Draft, ForPublicRelease
}

internal static class AnnotationStampNames
{
    internal static PdfStampName? Parse(string? name)=>name switch
    {
        "Approved"=>PdfStampName.Approved,"Experimental"=>PdfStampName.Experimental,"NotApproved"=>PdfStampName.NotApproved,
        "AsIs"=>PdfStampName.AsIs,"Expired"=>PdfStampName.Expired,"NotForPublicRelease"=>PdfStampName.NotForPublicRelease,
        "Confidential"=>PdfStampName.Confidential,"Final"=>PdfStampName.Final,"Sold"=>PdfStampName.Sold,
        "Departmental"=>PdfStampName.Departmental,"ForComment"=>PdfStampName.ForComment,"TopSecret"=>PdfStampName.TopSecret,
        "Draft"=>PdfStampName.Draft,"ForPublicRelease"=>PdfStampName.ForPublicRelease,_=>null
    };
}
