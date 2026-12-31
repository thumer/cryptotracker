using System.Text.Json;
using CryptoTracker.Application;
using CryptoTracker.Application.Assistent;
using CryptoTracker.Application.Import;
using CryptoTracker.Infrastructure;
using CryptoTracker.Infrastructure.Assistent;
using FluentAssertions;

namespace CryptoTracker.Tests.Application;

/// <summary>Läuft auf den erfundenen Beispieldaten; das Sprachmodell ist nachgestellt.</summary>
public sealed class AssistentTests
{
    private sealed class Modell(Func<IReadOnlyList<Modelleintrag>, IReadOnlyList<Werkzeugangebot>, Modellantwort> antwort) : IAssistentmodell
    {
        public List<IReadOnlyList<Modelleintrag>> Anfragen { get; } = [];
        public bool Eingerichtet { get; init; } = true;
        public string Name => "Test";

        public Task<Modellantwort> AntworteAsync(string anweisungen, IReadOnlyList<Modelleintrag> verlauf, IReadOnlyList<Werkzeugangebot> werkzeuge, CancellationToken abbruch)
        {
            Anfragen.Add([.. verlauf]);
            return Task.FromResult(antwort(verlauf, werkzeuge));
        }
    }

    private sealed class Person : IBearbeiterquelle
    {
        public Bearbeiter Aktuell { get; set; } = new(Guid.NewGuid(), "Anna");
    }

    private sealed class Ohne : INachweisschreiber
    {
        public byte[] Excel(Nachweis nachweis, Nachweisstand stand) => [];
        public byte[] Pdf(Nachweis nachweis, Nachweisstand stand) => [];
    }

    private readonly Beispieldaten _daten = new();
    private readonly Person _person = new();

    private Assistentwerkzeuge Werkzeuge() => new(_daten, _daten, _daten, new Importdienst(_daten, _daten, _daten, TimeProvider.System), new Finanzamt(_daten, new Ohne(), _daten, TimeProvider.System), TimeProvider.System);

    private Assistentdienst Dienst(IAssistentmodell modell, Assistentkosten? kosten = null) => new(_daten, Werkzeuge(), _daten, modell, kosten ?? new Assistentkosten(), _person, TimeProvider.System);

    private async Task<string> Ruf(string name, string angaben = "{}")
    {
        using var json = JsonDocument.Parse(angaben);
        return JsonSerializer.Serialize(await Werkzeuge().Alle().Single(w => w.Angebot.Name == name).Ausfuehren(new Angaben(json.RootElement), default));
    }

    private static Modellantwort Text(string text) => new(text, [], [], new Tokens(1000, 0, 100));

    [Fact]
    public async Task Frage_SiehtMitWerkzeugNachUndBehaeltNurEchteVerweise()
    {
        var modell = new Modell((verlauf, _) => verlauf[^1] is Werkzeugergebnis
            ? Text("Siehe [X34] und [X99999].")
            : new Modellantwort(null, [new Werkzeugaufruf("1", "bestand_lesen", """{"person":"Bert"}""")], [new Modellrohdaten("{}")], new Tokens(500, 0, 10)));

        var gespraech = await Dienst(modell).FrageAsync(null, " Was hat Bert? ", default);

        gespraech.Nachrichten.Select(n => n.Text).Should().Equal("Was hat Bert?", "Siehe [X34] und.");
        gespraech.Nachrichten[1].Schritte.Should().Equal("sieht den Bestand an");
        modell.Anfragen[1].OfType<Werkzeugergebnis>().Single().Ergebnis.Should().Contain("\"person\":\"Bert\"").And.NotContain("Anna");
        _daten.Assistentbuch().Verbrauch.Values.Single().Should().Be(new Tokens(1500, 0, 110));
    }

    [Fact]
    public async Task Gespraech_SiehtNurWerEsBegonnenHat()
    {
        var dienst = Dienst(new Modell((_, _) => Text("Ja.")));
        var gespraech = await dienst.FrageAsync(null, "Frage", default);

        _person.Aktuell = new Bearbeiter(Guid.NewGuid(), "Bert");
        dienst.Lage().Gespraeche.Should().BeEmpty();
        dienst.Zeige(gespraech.Id).Should().BeNull();
        dienst.Loesche(gespraech.Id);
        _daten.Assistentbuch().Gespraeche.Should().ContainSingle();
        await FluentActions.Awaiting(() => dienst.FrageAsync(gespraech.Id, "Weiter", default)).Should().ThrowAsync<Assistentablehnung>();
    }

    [Fact]
    public async Task Monatslimit_LaesstNichtsMehrHinaus()
    {
        var modell = new Modell((_, _) => new Modellantwort("Ja.", [], [], new Tokens(1_000_000, 0, 0)));
        var dienst = Dienst(modell, new Assistentkosten { MonatslimitEuro = 2m });
        await dienst.FrageAsync(null, "Erste", default);

        await FluentActions.Awaiting(() => dienst.FrageAsync(null, "Zweite", default)).Should().ThrowAsync<Assistentablehnung>().WithMessage("*Monatslimit*");
        modell.Anfragen.Should().HaveCount(1);
    }

    [Fact]
    public async Task ImmerNurWerkzeuge_EndetMitEinerAntwortOhneWerkzeuge()
    {
        var modell = new Modell((_, werkzeuge) => werkzeuge.Count == 0 ? Text("Fertig.") : new Modellantwort(null, [new Werkzeugaufruf("1", "gibt_es_nicht", "kaputt")], [], Tokens.Keine));

        (await Dienst(modell).FrageAsync(null, "Frage", default)).Nachrichten[1].Text.Should().Be("Fertig.");
        modell.Anfragen.Should().HaveCount(6);
    }

    [Fact]
    public async Task Problem_SpeichertKeineFrage()
    {
        var dienst = Dienst(new Modell((_, _) => Modellantwort.Gescheitert(Modellproblem.Ausgelastet)));
        await FluentActions.Awaiting(() => dienst.FrageAsync(null, "Frage", default)).Should().ThrowAsync<Assistentablehnung>().WithMessage("*ausgelastet*");
        await FluentActions.Awaiting(() => Dienst(new Modell((_, _) => Text("")) { Eingerichtet = false }).FrageAsync(null, "Frage", default)).Should().ThrowAsync<Assistentablehnung>().WithMessage("*nicht eingerichtet*");
        dienst.Lage().Gespraeche.Should().BeEmpty();
    }

    [Fact]
    public async Task Verbindungstest_GehtDenGanzenWegOhneDaten()
    {
        var modell = new Modell((verlauf, werkzeuge) => verlauf[^1] is Werkzeugergebnis w ? Text(w.Ergebnis)
            : new Modellantwort(null, [new Werkzeugaufruf("1", "bestand_lesen", "{}"), new Werkzeugaufruf("2", werkzeuge[0].Name, "{}")], [], Tokens.Keine));

        (await Dienst(modell).PruefeVerbindungAsync(default)).Should().Be("Das Sprachmodell antwortet und kann nachsehen.");
        modell.Anfragen[1].OfType<Werkzeugergebnis>().Select(w => w.Ergebnis).Should().Equal("Beim Verbindungstest gesperrt.", "Marille");
        _daten.Assistentbuch().Gespraeche.Should().BeEmpty();
    }

    [Fact]
    public async Task Werkzeuge_GebenNieTransaktionsnummernAdressenOderNotizenHeraus()
    {
        var nummern = _daten.Zeilen().Transaktionen.Select(t => t.TransactionId).OfType<string>().Distinct().ToList();
        var zeilen = Vorgangsliste.Erstelle(_daten.Lade());
        zeilen.Should().Contain(z => z.Links.Count > 0);
        var adressen = zeilen.Select(z => z.Empfaenger?.Adresse).OfType<string>().Distinct().ToList();
        adressen.Should().NotBeEmpty();
        void Sauber(string ergebnis)
        {
            foreach (var nummer in nummern)
                ergebnis.Should().NotContainEquivalentOf(nummer);
            ergebnis.Should().NotContain("https://").And.NotContain("beispiel-").And.NotContain("Hosting").And.NotContain("ohne Beleg");
            foreach (var link in zeilen.SelectMany(z => z.Links))
                ergebnis.Should().NotContain(link.Explorer);
            foreach (var adresse in adressen)
                ergebnis.Should().NotContain(adresse);
        }

        foreach (var w in Werkzeuge().Alle())
        {
            JsonDocument.Parse(w.Angebot.Schema).RootElement.GetProperty("type").GetString().Should().Be("object");
            Sauber(await Ruf(w.Angebot.Name, """{"person":"Anna","jahr":2025,"id":"X20"}"""));
            Sauber(await Ruf(w.Angebot.Name));
        }
        foreach (var notiz in Klaerung.Erstelle(_daten.Lade(), await _daten.LadeAsync(default)).Notizen)
            (await Ruf("zu_klaeren_lesen")).Should().NotContain(notiz.Text);
        foreach (var z in zeilen)
        {
            var ergebnis = await Ruf("vorgang_ansehen", $$"""{"id":"{{z.Id}}"}""");
            ergebnis.Should().NotContain("fehler");
            Sauber(ergebnis);
        }
    }

    [Fact]
    public async Task Werkzeuge_LiefernDieselbenZahlenWieDieSeiten()
    {
        var plan = Planen.Berechne(_daten.Lade(), new Planauftrag("anna_binance", "SOL", 5m, 60m), DateTimeOffset.UtcNow).Antwort!;
        using var json = JsonDocument.Parse(await Ruf("verkauf_rechnen", """{"person":"anna","wallet":"Binance","coin":"sol","menge":5}"""));
        json.RootElement.GetProperty("Steuer").GetDecimal().Should().Be(plan.Steuer!.Value);
        (await Ruf("verkauf_rechnen", """{"person":"Anna"}""")).Should().Contain("fehler");
        (await Ruf("vorgaenge_suchen", """{"person":"Bert","coin":"ADA","art":"Transfer"}""")).Should().Contain("\"gefunden\":3");
        (await Ruf("steuerjahre_lesen", """{"person":"Anna","jahr":2024}""")).Should().Contain("einschaetzung");
        (await Ruf("zeitraeume_lesen", """{"person":"Anna"}""")).Should().Contain("2022-01-01").And.NotContain("Bert");
    }

    [Fact]
    public void Plausibilitaet_FindetDoppelteUndUngewoehnlicheKurse()
    {
        var kauf = Vorgangsliste.Erstelle(_daten.Lade()).First(z => z.Art == Vorgangsart.Kauf);
        Vorgangszeile Neu(string id, int minuten, decimal euro) => kauf with { Id = id, Zeit = kauf.Zeit.AddMinutes(minuten), NachMenge = 1m, WertEur = euro };

        Plausibilitaet.Pruefe([Neu("H1", 0, 100m), Neu("H2", 10, 100m), Neu("H3", 300, 400m)])
            .Select(a => (a.Art, string.Join(",", a.Vorgaenge))).Should().BeEquivalentTo([(Auffaelligkeitsart.VielleichtDoppelt, "H1,H2"), (Auffaelligkeitsart.UngewoehnlicherKurs, "H3")]);
    }

    [Fact]
    public void Antwort_DesDienstesWirdGelesen()
    {
        using var json = JsonDocument.Parse("""
            {"status":"completed","output":[{"type":"reasoning","id":"r","encrypted_content":"x"},{"type":"function_call","call_id":"c","name":"bestand_lesen","arguments":"{}"},
             {"type":"message","content":[{"type":"output_text","text":"Hallo"}]}],"usage":{"input_tokens":50,"input_tokens_details":{"cached_tokens":20},"output_tokens":7}}
            """);
        var antwort = FoundryModell.Lies(json.RootElement);
        antwort.Text.Should().Be("Hallo");
        antwort.Aufrufe.Should().Equal(new Werkzeugaufruf("c", "bestand_lesen", "{}"));
        antwort.Tokens.Should().Be(new Tokens(50, 20, 7));
        FoundryModell.Eingabe([new Modelltext(true, "a"), .. antwort.Ausgabe, new Werkzeugergebnis("c", "1")]).Should().HaveCount(5);

        using var zuLang = JsonDocument.Parse("""{"status":"incomplete","incomplete_details":{"reason":"max_output_tokens"}}""");
        FoundryModell.Lies(zuLang.RootElement).Problem.Should().Be(Modellproblem.ZuLang);
    }
}
