using CryptoTracker.Application.Assistent;

namespace CryptoTracker.Infrastructure.Assistent;

/// <summary>Spielt das Sprachmodell mit festen Sätzen nach. Die Werkzeuge laufen wirklich, nach außen geht nichts.</summary>
public sealed class Beispielmodell : IAssistentmodell
{
    public bool Eingerichtet => true;
    public string Name => "Beispiel ohne Sprachmodell";

    public Task<Modellantwort> AntworteAsync(string anweisungen, IReadOnlyList<Modelleintrag> verlauf, IReadOnlyList<Werkzeugangebot> werkzeuge, CancellationToken abbruch)
        => Task.FromResult(verlauf[^1] is Modellbilder
            ? new Modellantwort(null, [new Werkzeugaufruf("a", "bestand_melden", """
                {"coins":[{"kuerzel":"BTC","menge":"0.2795","unsicher":false},{"kuerzel":"ADA","menge":"1855","unsicher":false},{"kuerzel":"SOL","menge":"35.9","unsicher":true},{"kuerzel":"DOT","menge":"1.25","unsicher":false}]}
                """)], [], new Tokens(1500, 0, 100))
            : verlauf[^1] is Werkzeugergebnis || werkzeuge.Count == 0
            ? new Modellantwort("""
                Das ist eine Beispielantwort. Hier ist kein Sprachmodell angeschlossen, nachgesehen wurde aber wirklich.

                1. Bei Bert liegen seit dem Transfer vom 20.01.2023 [X34] 50 ADA auf dem Ledger.
                2. Bei Anna ist aus dem Jahr 2022 noch unklar, ob von Binance alles eingelesen ist. Das siehst du unter „Was ist schon eingelesen?“.
                """, [], [], new Tokens(3000, 0, 200))
            : new Modellantwort(null, [new Werkzeugaufruf("a", "auffaelligkeiten_suchen", "{}"), new Werkzeugaufruf("b", "zeitraeume_lesen", "{}")], [], new Tokens(2000, 0, 50)));
}
