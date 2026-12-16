using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

namespace FgTransports.Documents;

/// <summary>
/// Facture électronique Factur-X : le PDF lisible (PDF/A-3) qui contient le fichier XML « factur-x.xml »
/// au format CII, profil EN 16931. C'est ce fichier unique qui est conservé 10 ans et transmis à la plateforme agréée.
/// </summary>
public static class FacturX
{
    public const string Profil = "urn:cen.eu:en16931:2017";
    public const string NomFichierXml = "factur-x.xml";

    private static readonly XNamespace Rsm = "urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100";
    private static readonly XNamespace Ram = "urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100";
    private static readonly XNamespace Udt = "urn:un:unece:uncefact:data:standard:UnqualifiedDataType:100";
    private static readonly XNamespace Qdt = "urn:un:unece:uncefact:data:standard:QualifiedDataType:100";

    /// <summary>Produit le PDF Factur-X complet d'une facture ou d'un avoir.</summary>
    public static byte[] Produire(FactureDoc d)
    {
        var xml = Xml(d);
        return PdfTraceur.Produire(new GabaritFacture(d), doc => EmballerPdfA3(doc, xml, d));
    }

    private static string Montant(decimal v) => v.ToString("0.00", CultureInfo.InvariantCulture);
    private static string Date(DateTime d) => d.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    /// <summary>Catégorie de TVA (EN 16931) : S = normale, AE = autoliquidation, G = hors UE, E = exonéré.</summary>
    public static string Categorie(string regime, decimal taux) => regime switch
    {
        "UE" => "AE",
        "HORS_UE" => "G",
        _ => taux > 0 ? "S" : "E",
    };

    public static byte[] Xml(FactureDoc d)
    {
        var signe = d.Avoir ? -1m : 1m;   // un avoir (381) porte des montants positifs dans le XML
        var s = d.Societe;
        XElement Adresse(string? cp, IEnumerable<string?> lignes, string? ville, string? pays)
        {
            var l = lignes.Where(x => !string.IsNullOrWhiteSpace(x)).Take(3).ToList();
            var e = new XElement(Ram + "PostalTradeAddress");
            if (!string.IsNullOrWhiteSpace(cp)) e.Add(new XElement(Ram + "PostcodeCode", cp));
            string[] noms = ["LineOne", "LineTwo", "LineThree"];
            for (var i = 0; i < l.Count; i++) e.Add(new XElement(Ram + noms[i], l[i]));
            if (!string.IsNullOrWhiteSpace(ville)) e.Add(new XElement(Ram + "CityName", ville));
            e.Add(new XElement(Ram + "CountryID", string.IsNullOrWhiteSpace(pays) ? "FR" : pays));
            return e;
        }

        var siren = s.Siret is { Length: >= 9 } siret ? siret[..9] : null;
        var vendeur = new XElement(Ram + "SellerTradeParty",
            new XElement(Ram + "Name", s.NomComplet),
            siren is null ? null : new XElement(Ram + "SpecifiedLegalOrganization", new XElement(Ram + "ID", new XAttribute("schemeID", "0002"), siren)),
            Adresse(s.CodePostal, [s.Adresse1], s.Ville, string.IsNullOrWhiteSpace(s.Pays) ? "FR" : s.Pays),
            string.IsNullOrWhiteSpace(s.Tva) ? null : new XElement(Ram + "SpecifiedTaxRegistration", new XElement(Ram + "ID", new XAttribute("schemeID", "VA"), s.Tva.Replace(" ", ""))));
        var c = d.Client;
        var acheteur = new XElement(Ram + "BuyerTradeParty",
            new XElement(Ram + "ID", c.Code),
            new XElement(Ram + "Name", c.Adresse.Nom ?? c.Code),
            string.IsNullOrWhiteSpace(c.Siren) ? null : new XElement(Ram + "SpecifiedLegalOrganization", new XElement(Ram + "ID", new XAttribute("schemeID", "0002"), c.Siren.Replace(" ", ""))),
            Adresse(c.Adresse.CodePostal, c.Adresse.Lignes, c.Adresse.Ville, c.Adresse.Pays),
            string.IsNullOrWhiteSpace(c.Tva) ? null : new XElement(Ram + "SpecifiedTaxRegistration", new XElement(Ram + "ID", new XAttribute("schemeID", "VA"), c.Tva.Replace(" ", ""))));

        var lignes = d.Lignes.Select((l, i) => new XElement(Ram + "IncludedSupplyChainTradeLineItem",
            new XElement(Ram + "AssociatedDocumentLineDocument", new XElement(Ram + "LineID", i + 1),
                l.Dossier is null ? null : new XElement(Ram + "IncludedNote", new XElement(Ram + "Content", $"Dossier {l.Dossier} : {l.Detail}"))),
            new XElement(Ram + "SpecifiedTradeProduct",
                string.IsNullOrWhiteSpace(l.ArticleCode) ? null : new XElement(Ram + "SellerAssignedID", l.ArticleCode),
                new XElement(Ram + "Name", l.Libelle)),
            new XElement(Ram + "SpecifiedLineTradeAgreement",
                new XElement(Ram + "NetPriceProductTradePrice", new XElement(Ram + "ChargeAmount", Montant(Math.Abs(l.PrixUnitaire))))),   // BR-27 : prix jamais négatif
            new XElement(Ram + "SpecifiedLineTradeDelivery",
                new XElement(Ram + "BilledQuantity", new XAttribute("unitCode", "C62"), (l.Quantite * signe * (l.PrixUnitaire < 0 ? -1 : 1)).ToString("0.###", CultureInfo.InvariantCulture))),   // une remise : quantité négative
            new XElement(Ram + "SpecifiedLineTradeSettlement",
                new XElement(Ram + "ApplicableTradeTax",
                    new XElement(Ram + "TypeCode", "VAT"),
                    new XElement(Ram + "CategoryCode", Categorie(d.RegimeTva, l.TauxTva)),
                    new XElement(Ram + "RateApplicablePercent", l.TauxTva.ToString("0.##", CultureInfo.InvariantCulture))),
                new XElement(Ram + "SpecifiedTradeSettlementLineMonetarySummation", new XElement(Ram + "LineTotalAmount", Montant(l.MontantHt * signe))))));

        var tva = d.Tva.Select(v =>
        {
            var cat = Categorie(d.RegimeTva, v.Taux);
            return new XElement(Ram + "ApplicableTradeTax",
                new XElement(Ram + "CalculatedAmount", Montant(v.Montant * signe)),
                new XElement(Ram + "TypeCode", "VAT"),
                cat is "AE" or "G" ? new XElement(Ram + "ExemptionReason", d.MentionTva ?? "Exonération")
                    : cat == "E" ? new XElement(Ram + "ExemptionReason", "Exonération de TVA") : null,   // la mention France parle d'encaissements, pas d'exonération
                new XElement(Ram + "BasisAmount", Montant(v.Base * signe)),
                new XElement(Ram + "CategoryCode", cat),
                cat == "S" ? new XElement(Ram + "DueDateTypeCode", "72") : null,   // TVA acquittée sur les encaissements
                new XElement(Ram + "RateApplicablePercent", v.Taux.ToString("0.##", CultureInfo.InvariantCulture)));
        });

        var reglement = new XElement(Ram + "ApplicableHeaderTradeSettlement",
            new XElement(Ram + "InvoiceCurrencyCode", "EUR"),
            d.CodePaiementFacturX is not { } code ? null : new XElement(Ram + "SpecifiedTradeSettlementPaymentMeans",
                new XElement(Ram + "TypeCode", code),
                // virement : notre compte (IBAN) ; chèque, LCR, prélèvement : le code seul
                code is "30" or "42" or "58" && !string.IsNullOrWhiteSpace(d.Iban)
                    ? new XElement(Ram + "PayeePartyCreditorFinancialAccount", new XElement(Ram + "IBANID", d.Iban.Replace(" ", ""))) : null),
            tva,
            d.Avoir ? null : new XElement(Ram + "SpecifiedTradePaymentTerms",
                new XElement(Ram + "Description", d.Conditions ?? d.Echeance),
                new XElement(Ram + "DueDateDateTime", new XElement(Udt + "DateTimeString", new XAttribute("format", "102"), Date(d.DateEcheance)))),
            new XElement(Ram + "SpecifiedTradeSettlementHeaderMonetarySummation",
                new XElement(Ram + "LineTotalAmount", Montant(d.TotalHt * signe)),
                new XElement(Ram + "TaxBasisTotalAmount", Montant(d.TotalHt * signe)),
                new XElement(Ram + "TaxTotalAmount", new XAttribute("currencyID", "EUR"), Montant(d.TotalTva * signe)),
                new XElement(Ram + "GrandTotalAmount", Montant(d.TotalTtc * signe)),
                new XElement(Ram + "DuePayableAmount", Montant(d.TotalTtc * signe))),
            d.FactureOrigine is null ? null : new XElement(Ram + "InvoiceReferencedDocument",
                new XElement(Ram + "IssuerAssignedID", d.FactureOrigine),
                d.DateFactureOrigine is { } o ? new XElement(Ram + "FormattedIssueDateTime", new XElement(Qdt + "DateTimeString", new XAttribute("format", "102"), Date(o))) : null));

        var notes = new List<XElement>();
        if (!string.IsNullOrWhiteSpace(d.MentionTva)) notes.Add(new XElement(Ram + "IncludedNote", new XElement(Ram + "Content", d.MentionTva), new XElement(Ram + "SubjectCode", "TXD")));
        if (!d.Avoir && !string.IsNullOrWhiteSpace(d.Conditions)) notes.Add(new XElement(Ram + "IncludedNote", new XElement(Ram + "Content", d.Conditions), new XElement(Ram + "SubjectCode", "PMT")));
        if (d.Motif is not null) notes.Add(new XElement(Ram + "IncludedNote", new XElement(Ram + "Content", "Motif de l'avoir : " + d.Motif)));

        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null),
            new XElement(Rsm + "CrossIndustryInvoice",
                new XAttribute(XNamespace.Xmlns + "rsm", Rsm), new XAttribute(XNamespace.Xmlns + "ram", Ram),
                new XAttribute(XNamespace.Xmlns + "udt", Udt), new XAttribute(XNamespace.Xmlns + "qdt", Qdt),
                new XElement(Rsm + "ExchangedDocumentContext",
                    new XElement(Ram + "GuidelineSpecifiedDocumentContextParameter", new XElement(Ram + "ID", Profil))),
                new XElement(Rsm + "ExchangedDocument",
                    new XElement(Ram + "ID", d.Numero),
                    new XElement(Ram + "TypeCode", d.Avoir ? "381" : "380"),
                    new XElement(Ram + "IssueDateTime", new XElement(Udt + "DateTimeString", new XAttribute("format", "102"), Date(d.DateFacture))),
                    notes),
                new XElement(Rsm + "SupplyChainTradeTransaction",
                    lignes,
                    new XElement(Ram + "ApplicableHeaderTradeAgreement", vendeur, acheteur),
                    new XElement(Ram + "ApplicableHeaderTradeDelivery"),
                    reglement)));
        using var m = new MemoryStream();
        using (var w = System.Xml.XmlWriter.Create(m, new System.Xml.XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true }))
            doc.Save(w);
        return m.ToArray();
    }

    /// <summary>Ajoute au PDF ce que demandent PDF/A-3 et Factur-X : métadonnées XMP, profil de couleur, XML attaché.</summary>
    private static void EmballerPdfA3(PdfDocument doc, byte[] xml, FactureDoc d)
    {
        var quand = DateTime.Now;
        doc.Info.Title = $"{d.Titre} {d.Numero}";
        doc.Info.Author = d.Societe.NomComplet;
        doc.Info.Subject = $"{d.Titre} {d.Numero} — {d.Client.Adresse.Nom}";
        doc.Info.Creator = "FG Transports";
        doc.Info.CreationDate = quand;
        doc.Info.ModificationDate = quand;
        if (doc.Version < 17) doc.Version = 17;
        var catalogue = doc.Internals.Catalog;

        // XML attaché, relation « Data » (Factur-X)
        var fichier = new PdfDictionary(doc);
        fichier.Elements["/Type"] = new PdfName("/EmbeddedFile");
        fichier.Elements["/Subtype"] = new PdfName("/text#2Fxml");
        var parametres = new PdfDictionary(doc);
        parametres.Elements["/ModDate"] = new PdfDate(quand);
        parametres.Elements["/Size"] = new PdfInteger(xml.Length);
        fichier.Elements["/Params"] = parametres;
        fichier.CreateStream(xml);
        doc.Internals.AddObject(fichier);
        var ef = new PdfDictionary(doc);
        ef.Elements["/F"] = fichier.Reference;
        ef.Elements["/UF"] = fichier.Reference;
        var spec = new PdfDictionary(doc);
        spec.Elements["/Type"] = new PdfName("/Filespec");
        spec.Elements["/F"] = new PdfString(NomFichierXml);
        spec.Elements["/UF"] = new PdfString(NomFichierXml);
        spec.Elements["/Desc"] = new PdfString("Factur-X");
        spec.Elements["/AFRelationship"] = new PdfName("/Data");
        spec.Elements["/EF"] = ef;
        doc.Internals.AddObject(spec);
        var noms = new PdfArray(doc);
        noms.Elements.Add(new PdfString(NomFichierXml));
        noms.Elements.Add(spec.Reference!);
        var arbre = new PdfDictionary(doc);
        arbre.Elements["/Names"] = noms;
        var names = new PdfDictionary(doc);
        names.Elements["/EmbeddedFiles"] = arbre;
        catalogue.Elements["/Names"] = names;
        var af = new PdfArray(doc);
        af.Elements.Add(spec.Reference);
        catalogue.Elements["/AF"] = af;

        // profil de couleur (sRGB) et intention de sortie PDF/A
        var icc = new PdfDictionary(doc);
        icc.Elements["/N"] = new PdfInteger(3);
        icc.CreateStream(ProfilIcc.Srgb());
        doc.Internals.AddObject(icc);
        var intention = new PdfDictionary(doc);
        intention.Elements["/Type"] = new PdfName("/OutputIntent");
        intention.Elements["/S"] = new PdfName("/GTS_PDFA1");
        intention.Elements["/OutputConditionIdentifier"] = new PdfString("sRGB");
        intention.Elements["/Info"] = new PdfString("sRGB IEC61966-2.1");
        intention.Elements["/DestOutputProfile"] = icc.Reference;
        doc.Internals.AddObject(intention);
        var intentions = new PdfArray(doc);
        intentions.Elements.Add(intention.Reference!);
        catalogue.Elements["/OutputIntents"] = intentions;

        // métadonnées XMP (PDF/A-3B + extension Factur-X)
        var meta = new PdfDictionary(doc);
        meta.Elements["/Type"] = new PdfName("/Metadata");
        meta.Elements["/Subtype"] = new PdfName("/XML");
        meta.CreateStream(Encoding.UTF8.GetBytes(Xmp(doc, d, quand)));
        doc.Internals.AddObject(meta);
        catalogue.Elements["/Metadata"] = meta.Reference;
    }

    private static string Echapper(string? s) => System.Security.SecurityElement.Escape(s ?? "") ?? "";

    private static string Xmp(PdfDocument doc, FactureDoc d, DateTime quand)
    {
        var date = quand.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
        return $"""
            <?xpacket begin="﻿" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
             <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
              <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/">
               <pdfaid:part>3</pdfaid:part>
               <pdfaid:conformance>B</pdfaid:conformance>
              </rdf:Description>
              <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/">
               <dc:title><rdf:Alt><rdf:li xml:lang="x-default">{Echapper(doc.Info.Title)}</rdf:li></rdf:Alt></dc:title>
               <dc:creator><rdf:Seq><rdf:li>{Echapper(doc.Info.Author)}</rdf:li></rdf:Seq></dc:creator>
               <dc:description><rdf:Alt><rdf:li xml:lang="x-default">{Echapper(doc.Info.Subject)}</rdf:li></rdf:Alt></dc:description>
              </rdf:Description>
              <rdf:Description rdf:about="" xmlns:pdf="http://ns.adobe.com/pdf/1.3/">
               <pdf:Producer>{Echapper(doc.Info.Producer)}</pdf:Producer>
              </rdf:Description>
              <rdf:Description rdf:about="" xmlns:xmp="http://ns.adobe.com/xap/1.0/">
               <xmp:CreatorTool>FG Transports</xmp:CreatorTool>
               <xmp:CreateDate>{date}</xmp:CreateDate>
               <xmp:ModifyDate>{date}</xmp:ModifyDate>
              </rdf:Description>
              <rdf:Description rdf:about="" xmlns:pdfaExtension="http://www.aiim.org/pdfa/ns/extension/" xmlns:pdfaSchema="http://www.aiim.org/pdfa/ns/schema#" xmlns:pdfaProperty="http://www.aiim.org/pdfa/ns/property#">
               <pdfaExtension:schemas>
                <rdf:Bag>
                 <rdf:li rdf:parseType="Resource">
                  <pdfaSchema:schema>Factur-X PDFA Extension Schema</pdfaSchema:schema>
                  <pdfaSchema:namespaceURI>urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#</pdfaSchema:namespaceURI>
                  <pdfaSchema:prefix>fx</pdfaSchema:prefix>
                  <pdfaSchema:property>
                   <rdf:Seq>
                    <rdf:li rdf:parseType="Resource"><pdfaProperty:name>DocumentFileName</pdfaProperty:name><pdfaProperty:valueType>Text</pdfaProperty:valueType><pdfaProperty:category>external</pdfaProperty:category><pdfaProperty:description>name of the embedded XML invoice file</pdfaProperty:description></rdf:li>
                    <rdf:li rdf:parseType="Resource"><pdfaProperty:name>DocumentType</pdfaProperty:name><pdfaProperty:valueType>Text</pdfaProperty:valueType><pdfaProperty:category>external</pdfaProperty:category><pdfaProperty:description>INVOICE</pdfaProperty:description></rdf:li>
                    <rdf:li rdf:parseType="Resource"><pdfaProperty:name>Version</pdfaProperty:name><pdfaProperty:valueType>Text</pdfaProperty:valueType><pdfaProperty:category>external</pdfaProperty:category><pdfaProperty:description>The actual version of the Factur-X XML schema</pdfaProperty:description></rdf:li>
                    <rdf:li rdf:parseType="Resource"><pdfaProperty:name>ConformanceLevel</pdfaProperty:name><pdfaProperty:valueType>Text</pdfaProperty:valueType><pdfaProperty:category>external</pdfaProperty:category><pdfaProperty:description>The conformance level of the embedded Factur-X data</pdfaProperty:description></rdf:li>
                   </rdf:Seq>
                  </pdfaSchema:property>
                 </rdf:li>
                </rdf:Bag>
               </pdfaExtension:schemas>
              </rdf:Description>
              <rdf:Description rdf:about="" xmlns:fx="urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#">
               <fx:DocumentType>INVOICE</fx:DocumentType>
               <fx:DocumentFileName>{NomFichierXml}</fx:DocumentFileName>
               <fx:Version>1.0</fx:Version>
               <fx:ConformanceLevel>EN 16931</fx:ConformanceLevel>
              </rdf:Description>
             </rdf:RDF>
            </x:xmpmeta>
            <?xpacket end="w"?>
            """;
    }
}

/// <summary>Profil de couleur ICC (v2, écran RGB, primaires sRGB adaptées D50, gamma 2,2), écrit par le logiciel.</summary>
public static class ProfilIcc
{
    public static byte[] Srgb()
    {
        var tags = new List<(string Sig, byte[] Donnees)>
        {
            ("desc", Desc("sRGB IEC61966-2.1 (FG Transports)")),
            ("cprt", Texte("Domaine public")),
            ("wtpt", Xyz(0.9642, 1.0, 0.8249)),
            ("rXYZ", Xyz(0.4361, 0.2225, 0.0139)),
            ("gXYZ", Xyz(0.3851, 0.7169, 0.0971)),
            ("bXYZ", Xyz(0.1431, 0.0606, 0.7141)),
        };
        var courbe = Courbe(2.2);
        var nb = tags.Count + 3;
        var tailleTable = 4 + nb * 12;
        var corps = new MemoryStream();
        var table = new List<(string, int, int)>();
        var decalage = 128 + tailleTable;
        foreach (var (sig, data) in tags)
        {
            table.Add((sig, decalage + (int)corps.Length, data.Length));
            corps.Write(data); while (corps.Length % 4 != 0) corps.WriteByte(0);
        }
        var posCourbe = decalage + (int)corps.Length;
        corps.Write(courbe); while (corps.Length % 4 != 0) corps.WriteByte(0);
        foreach (var sig in new[] { "rTRC", "gTRC", "bTRC" }) table.Add((sig, posCourbe, courbe.Length));

        var total = 128 + tailleTable + (int)corps.Length;
        var o = new MemoryStream();
        U32(o, (uint)total); o.Write(new byte[4]); U32(o, 0x02100000);
        Ascii(o, "mntr"); Ascii(o, "RGB "); Ascii(o, "XYZ ");
        foreach (var v in new ushort[] { 2026, 1, 1, 0, 0, 0 }) { o.WriteByte((byte)(v >> 8)); o.WriteByte((byte)v); }
        Ascii(o, "acsp"); o.Write(new byte[4]); o.Write(new byte[4]); o.Write(new byte[4]); o.Write(new byte[4]); o.Write(new byte[8]);
        U32(o, 0); S15(o, 0.9642); S15(o, 1.0); S15(o, 0.8249); o.Write(new byte[4]); o.Write(new byte[16]); o.Write(new byte[28]);
        U32(o, (uint)nb);
        foreach (var (sig, off, len) in table) { Ascii(o, sig); U32(o, (uint)off); U32(o, (uint)len); }
        corps.Position = 0; corps.CopyTo(o);
        return o.ToArray();
    }

    private static void U32(Stream s, uint v) { s.WriteByte((byte)(v >> 24)); s.WriteByte((byte)(v >> 16)); s.WriteByte((byte)(v >> 8)); s.WriteByte((byte)v); }
    private static void Ascii(Stream s, string t) => s.Write(Encoding.ASCII.GetBytes(t));
    private static void S15(Stream s, double v) => U32(s, unchecked((uint)(int)Math.Round(v * 65536)));

    private static byte[] Xyz(double x, double y, double z)
    {
        var m = new MemoryStream(); Ascii(m, "XYZ "); m.Write(new byte[4]); S15(m, x); S15(m, y); S15(m, z); return m.ToArray();
    }

    private static byte[] Texte(string t)
    {
        var m = new MemoryStream(); Ascii(m, "text"); m.Write(new byte[4]); Ascii(m, t); m.WriteByte(0); return m.ToArray();
    }

    private static byte[] Desc(string t)
    {
        var m = new MemoryStream(); Ascii(m, "desc"); m.Write(new byte[4]);
        U32(m, (uint)t.Length + 1); Ascii(m, t); m.WriteByte(0);
        U32(m, 0); U32(m, 0);           // pas de description Unicode
        m.WriteByte(0); m.WriteByte(0); m.WriteByte(0); m.Write(new byte[67]);
        return m.ToArray();
    }

    private static byte[] Courbe(double gamma)
    {
        var m = new MemoryStream(); Ascii(m, "curv"); m.Write(new byte[4]); U32(m, 1);
        var g = (ushort)Math.Round(gamma * 256); m.WriteByte((byte)(g >> 8)); m.WriteByte((byte)g);
        return m.ToArray();
    }
}
