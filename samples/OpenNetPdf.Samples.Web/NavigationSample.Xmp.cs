using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class NavigationSample
{
    // Original teaching packet. Unknown properties remain inert; bytes include PI/comment/whitespace.
    private const string PacketText = """
        <?xml version="1.0" encoding="utf-8"?>
        <?xpacket begin="﻿" id="W5M0MpCehiHzreSzNTczkc9d"?>
        <x:xmpmeta xmlns:x="adobe:ns:meta/">
          <!-- Preserve this comment and the original whitespace. -->
          <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:demo="urn:pdf-library:sample">
              <dc:title><rdf:Alt><rdf:li xml:lang="pt-BR">Biblioteca PDF — ação</rdf:li><rdf:li xml:lang="ja">東京の文書</rdf:li></rdf:Alt></dc:title>
              <demo:inert>https://example.invalid/never-fetched &amp; unknown-property</demo:inert>
            </rdf:Description>
          </rdf:RDF>
        </x:xmpmeta>
        <?xpacket end="w"?>
        """;
    private static async Task<Result> Xmp(bool asynchronous, CancellationToken token)
    {
        var original = Encoding.UTF8.GetBytes(PacketText);
        using var builder = Builder(); Pages(builder, 2, token);
        builder.SetDocumentInfo(new PdfDocumentInfo { Title = "Independent Info title", Author = "AM" }, token);
        builder.SetXmpMetadata(original, token);
        // Mutating caller memory after admission must not mutate the retained packet.
        Array.Fill(original, (byte)'?');
        using var first = Slab(); using var repeated = Slab();
        await Save(builder, first, asynchronous, token).ConfigureAwait(false);
        await Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        using var chosen = Builder(); using var omitted = Builder();
        var source = await Open(first, asynchronous, token).ConfigureAwait(false);
        byte[]? sourcePacket; PdfDocumentInfo? sourceInfo;
        try
        {
            sourcePacket = await Packet(source, asynchronous, token).ConfigureAwait(false);
            sourceInfo = source.GetDocumentInfo(token);
            if (asynchronous)
            {
                await chosen.ImportPagesAsync(source, [1, 0], cancellationToken: token).ConfigureAwait(false);
                await omitted.ImportPagesAsync(source, [0], cancellationToken: token).ConfigureAwait(false);
            }
            else
            {
                chosen.ImportPages(source, [1, 0], cancellationToken: token);
                omitted.ImportPages(source, [0], cancellationToken: token);
            }
            // Document metadata is a caller choice, never an automatic import merge.
            chosen.SetXmpMetadata(sourcePacket, token); chosen.SetDocumentInfo(sourceInfo, token);
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        first.Dispose();
        using var final = Slab(); await Save(chosen, final, asynchronous, token).ConfigureAwait(false);
        var reopened = await Open(final, asynchronous, token).ConfigureAwait(false);
        byte[]? copiedPacket; PdfDocumentInfo? copiedInfo;
        try { copiedPacket = await Packet(reopened, asynchronous, token).ConfigureAwait(false); copiedInfo = reopened.GetDocumentInfo(token); }
        finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
        // Remove only XMP; independent Info must survive.
        chosen.SetXmpMetadata(null, token);
        using var removedBytes = Slab(); await Save(chosen, removedBytes, asynchronous, token).ConfigureAwait(false);
        var removed = await Open(removedBytes, asynchronous, token).ConfigureAwait(false);
        byte[]? removedPacket; PdfDocumentInfo? retainedInfo;
        try { removedPacket = await Packet(removed, asynchronous, token).ConfigureAwait(false); retainedInfo = removed.GetDocumentInfo(token); }
        finally { await Close(removed, asynchronous).ConfigureAwait(false); }
        using var omittedBytes = Slab(); await Save(omitted, omittedBytes, asynchronous, token).ConfigureAwait(false);
        var omittedDocument = await Open(omittedBytes, asynchronous, token).ConfigureAwait(false);
        byte[]? omittedPacket; PdfDocumentInfo? omittedInfo;
        try { omittedPacket = await Packet(omittedDocument, asynchronous, token).ConfigureAwait(false); omittedInfo = omittedDocument.GetDocumentInfo(token); }
        finally { await Close(omittedDocument, asynchronous).ConfigureAwait(false); }
        return new(final.ToArray(), new { status = StatusFor("xmp"), recipe = "xmp", asynchronous,
            expectedUtf8Packet = PacketText, sourcePacket, copiedPacket, sourceInfo, copiedInfo,
            removedPacket, retainedInfo, omittedPacket, omittedInfo, repeatedSaveBytes = repeated.Length,
            limitation = "Packet arrays are JSON base64 of actual decoded bytes. Expected literal packet is provided separately; no byte comparison was run during implementation. Metadata-date precedence is a consumer interpretation rule; getters expose actual independent stores, without synthesizing dates/title. Unknown namespaces do not authorize fetching or execution." });
    }
}
