// Was die API liefert; die Namen stehen gleich in CryptoTracker.Application.
export type Topf = 'Altbestand' | 'Neubestand'
export type Behandlung = 'Kryptoeinkunft' | 'Spekulation' | 'Steuerfrei'

export interface Stand {
  beispiel: boolean
  personen: string[]
  datenBis: string | null
}

export interface Platz {
  wallet: string
  walletname: string
  topf: Topf
  menge: number
  posten: number
  kosten: number | null
  einstand: number
  wert: number | null
  steuer: number | null
}

export interface Coin {
  symbol: string
  menge: number
  kurs: number | null
  wert: number | null
  einstand: number
  plaetze: Platz[]
}

export interface Topfsumme {
  wert: number
  einstand: number
  steuer: number | null
  ohneKurs: string[]
}

export interface Personenbestand {
  person: string
  wert: number
  altbestand: Topfsumme
  neubestand: Topfsumme
  coins: Coin[]
}

export interface Bestand {
  kursstand: string | null
  personen: Personenbestand[]
}

export type StationArt =
  | 'Kauf' | 'Zugang' | 'Unbelegt' | 'Tausch' | 'Transfer' | 'Uebergabe' | 'Heute' | 'Verkauf' | 'Zahlung' | 'Abgang'

export interface Station {
  id: string
  spalte: number
  art: StationArt
  von: string
  bis: string
  wallet: string
  walletname: string
  person: string
  symbol: string
  menge: number
  einstand: number
  topf: Topf | null
  vorgaenge: string[]
}

export interface Fadenschritt {
  stationId: string
  art: StationArt
  tag: string
  vorgangId: string | null
  walletname: string
  person: string
  symbol: string
  menge: number
}

export interface Faden {
  einstand: number
  topf: Topf
  angeschafft: string
  schritte: Fadenschritt[]
}

export interface Flussbild {
  stationen: Station[]
  faeden: Faden[]
}

export type Vorgangsart =
  | 'Kauf' | 'Verkauf' | 'Zahlung' | 'Tausch' | 'Umstellung' | 'Transfer' | 'Uebergabe' | 'Zugang' | 'LaufendeEinkunft'
  | 'Unbelegt' | 'Gebuehr' | 'Geschenk' | 'Verloren' | 'Unbekannt' | 'Fehltausch'

/** Warum es bei einem Abgang nichts zu wählen gibt. */
export type OhneWahl = 'AllesWeg' | 'EinZugang' | 'NichtsErfasst'

/** Eine Überweisung auf der Seite eines Blockexplorers. */
export interface Kettenlink {
  explorer: string
  adresse: string
  /** Nur wenn Abgang und Zugang verschiedene Nummern haben. */
  seite: 'Abgang' | 'Zugang' | null
}

export interface Vorgangszeile {
  id: string
  zeit: string
  tag: string
  art: Vorgangsart
  person: string
  nachPerson: string | null
  walletname: string
  nachWalletname: string | null
  vonSymbol: string | null
  vonMenge: number | null
  nachSymbol: string | null
  nachMenge: number | null
  wertEur: number | null
  topf: Topf | null
  steuerpflichtig: boolean
  gewinn: number | null
  notiz: string | null
  /** Es waren mehrere Posten da; welche davon gehen, lässt sich ändern. */
  waehlbar: boolean
  /** `null`, wenn es etwas zu wählen gibt oder nichts weggeht. */
  ohneWahl: OhneWahl | null
  /** Die Person hat die Coins selbst gewählt oder bestätigt. */
  festgelegt: boolean
  links: Kettenlink[]
  /** Statt einer Nummer aus der Blockchain steht nur eine interne Angabe der Börse da. */
  nurIntern: boolean
  empfaenger: Empfaenger | null
  /** Von der anderen Seite gibt es keine Liste; ihr Wallet lässt sich nennen oder ändern. `wallet` ist `null`, wenn noch keines genannt ist. */
  gegenwallet: { wallet: string | null; ziel: boolean; gegenueber: string } | null
}

/** Wohin die Coins gingen. */
export interface Empfaenger {
  adresse: string
  link: Kettenlink | null
}

export interface Buchungsangabe {
  notiz: string | null
  links: Kettenlink[]
  empfaenger: Empfaenger | null
}

export interface Ergebnisteil {
  postenId: string
  topf: Topf
  angeschafft: string
  menge: number
  erloes: number | null
  kosten: number | null
  gewinn: number | null
  behandlung: Behandlung
}

export interface Herkunft {
  symbol: string
  menge: number
  einstand: number
  saetze: string[]
  bild: Flussbild
  platz: Platz | null
  person: string | null
  vorgang: Vorgangszeile | null
  teile: Ergebnisteil[]
  /** Je Vorgang im Bild; fehlt, wo es nichts zum Nachsehen gibt. */
  angaben: Partial<Record<string, Buchungsangabe>>
}

export interface Walletinhalt {
  wallet: string
  walletname: string
  person: string
  /** Alles, was je darin lag; zuerst, worin die meisten Euro steckten. */
  coins: string[]
  leer: boolean
}

/** Gleichartige Buchungen in ein Wallet oder aus ihm. `wallet` ist das eigene Wallet auf der anderen Seite, `symbol` der andere Coin bei einem Tausch. */
export interface Walletzeile {
  art: Vorgangsart
  wallet: string | null
  walletname: string | null
  person: string | null
  symbol: string | null
  menge: number
  euro: number | null
  buchungen: { vorgangId: string; tag: string; menge: number }[]
}

/** Womit der Weg der Coins begann oder endete; ohne `art` sind sie heute noch da. */
export interface Geldzeile {
  art: Vorgangsart | null
  walletname: string
  person: string
  symbol: string
  menge: number
  euro: number | null
  von: string
  bis: string
}

export interface Walletansicht {
  wallet: string
  walletname: string
  person: string
  symbol: string
  hinein: Walletzeile[]
  heraus: Walletzeile[]
  heute: number
  saetze: string[]
  bild: Flussbild
  anfaenge: Geldzeile[]
  enden: Geldzeile[]
  angaben: Herkunft['angaben']
}

export type KlaerungArt =
  | 'NichtEingeordnet' | 'BestandReichtNicht' | 'HerkunftUnbelegt' | 'VerbleibUnbekannt' | 'KursFehlt' | 'ZuordnungPasstNicht' | 'AltbestandVerwendet'

export interface Klaerpunkt {
  art: KlaerungArt
  vorgangId: string
  tag: string
  person: string
  walletname: string
  symbol: string
  menge: number
  betroffen: number | null
  notiz: string | null
  /** Nur bei „NichtEingeordnet“. */
  eingang: boolean | null
}

export type Einstufung = 'Zahlung' | 'Geschenk' | 'Verloren' | 'Unbekannt' | 'OhneKosten' | 'LaufendeEinkunft' | 'Unbelegt' | 'Ignorieren' | 'Gebuehr'

export interface Einordnung {
  vorgangId: string
  tag: string
  person: string
  walletname: string
  symbol: string
  menge: number
  eingang: boolean
  einstufung: Einstufung | null
  gegenwallet: string | null
}

export interface Klaerung {
  notizen: { titel: string; text: string }[]
  /** Fragen, die du als erledigt markiert hast. */
  erledigteNotizen: { titel: string; text: string }[]
  offen: Klaerpunkt[]
  erledigt: Klaerpunkt[]
  fehlendeKurse: string[]
  eingeordnet: Einordnung[]
  offeneWege: OffenerWeg[]
}

/** Hier reißt der Weg von Coins ab: `Rest` liegt in einem Wallet ohne Liste, bei `Fehlt` ging mehr weg, als da war. */
export interface OffenerWeg {
  art: 'Rest' | 'Fehlt'
  vorgangId: string | null
  /** Zu dieser Zeit schließt ein Eintrag die Lücke. */
  tag: string
  uhrzeit: string
  person: string
  wallet: string
  walletname: string
  symbol: string
  menge: number
  wert: number | null
}

export interface Zuordnungsteil {
  postenId: string
  menge: number
}

export type Beginnart = 'Kauf' | 'Zugang' | 'Unbelegt'

export interface Postenwahl {
  id: string
  topf: Topf
  angeschafft: string
  menge: number
  gewaehlt: number
  standard: number
  kosten: number | null
  einstand: number
  herkunft: { art: Beginnart; tag: string; walletname: string; symbole: string[] }
}

export interface Zuordnungseintrag {
  vorgangId: string
  zeit: string
  /** null: ab hier gilt wieder die Standardregel. */
  teile: Zuordnungsteil[] | null
  altbestandFreigegeben: boolean
  begruendung: string | null
}

export interface Zuordnung {
  vorgang: Vorgangszeile
  symbol: string
  gesucht: number
  freigabe: boolean
  nurHerkunft: boolean
  posten: Postenwahl[]
  eintrag: Zuordnungseintrag | null
  verlauf: Zuordnungseintrag[]
  vorschlag: { vormerkungId: string; tag: string; teile: Zuordnungsteil[] } | null
  /** Warum sich nichts mehr ändern lässt; sonst null. */
  festgeschrieben: string | null
}

export interface Zuordnungseingabe {
  teile: Zuordnungsteil[]
  altbestandFreigegeben: boolean
  begruendung?: string
}

export interface Wirkung {
  teile: Ergebnisteil[]
  gewinn: number | null
  jahre: { person: string; jahr: number; gewinnVorher: number | null; gewinnNachher: number | null; steuerVorher: number; steuerNachher: number }[]
  bestand: { person: string; symbol: string; topf: Topf; vorher: number; nachher: number }[]
  passtNichtMehr: Vorgangszeile[]
  /** Warum sich nichts mehr ändern lässt; sonst null. */
  festgeschrieben: string | null
}

export interface Planauftrag {
  wallet: string
  symbol: string
  menge: number
  kurs: number
  altbestandFreigegeben: boolean
  teile?: Zuordnungsteil[]
}

export interface Plan {
  person: string
  walletname: string
  frei: number
  gesperrt: number
  nurHerkunft: boolean
  posten: Postenwahl[]
  teile: Ergebnisteil[]
  fehlmenge: number
  erloes: number
  kosten: number | null
  gewinn: number | null
  steuer: number | null
  jahr: number
  imJahrBisher: number
  zusaetzlicheSteuer: number | null
  bleibt: number | null
}

export interface Vormerkungsansicht {
  vormerkung: {
    id: string
    wallet: string
    symbol: string
    menge: number
    kurs: number
    altbestandFreigegeben: boolean
    erloes: number
    gewinn: number | null
    steuer: number | null
    notiz: string | null
  }
  person: string
  walletname: string
  tag: string
  passenderVorgang: Vorgangszeile | null
}

export interface Jahresergebnis {
  kz171: number
  kz172: number
  kz173: number
  kz174: number
  kz175: number
  kz176: number
  spekulation: number
  steuerfreierErloes: number
  davonZahlungen: number
  vollstaendig: boolean
  offeneSteuer: number
}

export type Erklaerungsbedarf = 'Nichts' | 'Kleinbetrag' | 'NurVerlust' | 'Unklar' | 'Erklaeren'

export interface Jahreszeile {
  person: string
  jahr: number
  laeuft: boolean
  ergebnis: Jahresergebnis
  bedarf: Erklaerungsbedarf
  veraeusserungen: number
  festgeschrieben: string | null
  weichtAb: boolean
  /** Seit wann die Person das Jahr als verjährt vermerkt hat. */
  verjaehrt: string | null
}

export interface Veraeusserung {
  vorgangId: string
  tag: string
  art: 'Verkauf' | 'Zahlung' | 'Tausch'
  walletname: string
  symbol: string
  menge: number
  nachSymbol: string | null
  erloes: number | null
  kosten: number | null
  gewinn: number | null
  teile: { topf: Topf; behandlung: Behandlung; kennzahl: number | null }[]
}

export interface Bestandszeile {
  symbol: string
  walletname: string
  topf: Topf
  anfang: number
  ende: number
  kostenEnde: number | null
}

export interface Fassung {
  fassung: number
  zeit: string
  ergebnis: Jahresergebnis
  gueltig: boolean
  geoeffnet: string | null
  grund: string | null
}

export interface Jahr {
  nachweis: {
    person: string
    jahr: number
    mitKennzahlen: boolean
    ergebnis: Jahresergebnis
    einschaetzung: { bedarf: Erklaerungsbedarf; saetze: string[] }
    veraeusserungen: Veraeusserung[]
    bestand: Bestandszeile[]
    offen: string[]
    hinweise: string[]
  }
  /** Was sich seit dem Festschreiben geändert hat. */
  abweichung: string | null
  /** Warum sich das Jahr jetzt nicht festschreiben lässt. */
  sperrgrund: string | null
  fassungen: Fassung[]
  verjaehrt: string | null
  verjaehrbar: boolean
}

export type Sicherungslage = 'NichtEingerichtet' | 'Wartet' | 'Aktuell' | 'Ueberfaellig'

export interface Sicherung {
  lage: Sicherungslage
  schluessel: { kennung: string; seit: string } | null
  zugang: { seit: string } | null
  /** Die neueste zuerst; lesbar mit dem heutigen Schlüssel. */
  laeufe: { zeit: string; bytes: number; lesbar: boolean }[]
  letzteAenderung: string
  /** Es gibt noch keine Daten; ein Paket lässt sich einspielen. */
  leer: boolean
}

export type Boerse = 'Binance' | 'bitcoin.de' | 'Bitpanda'

export interface Importwallet {
  name: string
  anzeige: string
  person: string
  bis: string | null
  /** Gesetzt, wenn sich das Konto direkt abrufen lässt. */
  boerse: Boerse | null
}

export interface Importeintrag {
  id: string
  zeit: string
  walletname: string
  person: string
  quelle: string
  dateien: string[]
  zeilen: number
  von: string
  bis: string
}

export interface Importuebersicht {
  wallets: Importwallet[]
  personen: string[]
  importe: Importeintrag[]
}

export interface Zeitraum {
  von: string
  bis: string
}

export interface Luecke extends Zeitraum {
  eintraege: number
}

export interface Walletabdeckung {
  wallet: string
  anzeige: string
  person: string
  beginn: string | null
  ohneListe: boolean
  vollstaendig: Zeitraum[]
  luecken: Luecke[]
  monate: { monat: string; eintraege: number }[]
  angaben: (Zeitraum & { id: string; importId: string | null })[]
}

export interface Abdeckung {
  beginn: string | null
  heute: string
  wallets: Walletabdeckung[]
}

export interface Coinmenge {
  symbol: string
  menge: number
}

/** `echt` ist leer, wenn der Coin nicht nachgesehen wurde. */
export interface Coinvergleich {
  symbol: string
  echt: number | null
  berechnet: number
  stimmt: boolean
  unterschied: number
}

export interface Standansicht {
  id: string
  tag: string
  zeit: string
  quelle: 'Eingetragen' | 'Boerse'
  notiz: string | null
  abweichungen: number
  coins: Coinvergleich[]
}

/** Der neueste Stand zuerst. */
export interface Walletstaende {
  wallet: string
  anzeige: string
  person: string
  boerse: Boerse | null
  staende: Standansicht[]
}

export interface Standuebersicht {
  /** Ob sich Mengen aus Bildern auslesen lassen. */
  bilder: boolean
  wallets: Walletstaende[]
}

export interface Bildcoin {
  symbol: string
  menge: number
  unsicher: boolean
}

export interface Bildergebnis {
  coins: Bildcoin[]
  tag: string | null
}

export type Zeilenzustand = 'Neu' | 'Vorhanden' | 'Pruefen' | 'Ausgelassen'

export interface Fund {
  handel: { vonSymbol: string; vonMenge: number; vonGebuehr: number; nachSymbol: string; nachMenge: number; nachGebuehr: number; fremdSymbol: string | null; fremdGebuehr: number } | null
  bewegung: { eingang: boolean; symbol: string; menge: number; gebuehr: number; kommentar: string | null; einstufung: Einstufung | null } | null
}

export interface Vorschauzeile {
  nr: number
  zeit: string
  datei: string
  zustand: Zeilenzustand
  grund: string | null
  fund: Fund
}

export interface Importvorschau {
  id: string
  wallet: string
  zeilen: Vorschauzeile[]
  bestand: { symbol: string; vorher: number; nachher: number; lautBoerse: number | null }[]
  hinweise: string[]
  sperre: string | null
  neueAdressen: number
}

export interface Importergebnis {
  id: string
  gespeichert: number
  einzuordnen: number
  kurseFehlen: number
  adressen: number
}

export interface Eigeneintrag {
  wallet: string
  eingang: boolean
  tag: string
  uhrzeit: string
  coin: string
  menge: number
  gebuehr: number
  einstufung: Einstufung | null
  gegenwallet: string | null
  kommentar: string
  transaktionsnummer: string
  adresse: string
}

export interface Boersenlage {
  schluesselSeit: string | null
  ab: string
  lauf: { wallet: string; schritt: string; fertig: number; gesamt: number; vorschau: Importvorschau | null; fehler: string | null; laeuft: boolean; zeitraum: Zeitraum | null } | null
}

export interface Nachricht {
  vonPerson: boolean
  text: string
  zeit: string
  schritte: string[]
}

export interface Gespraech {
  id: string
  titel: string
  zeit: string
  nachrichten: Nachricht[]
}

export interface Assistentlage {
  eingerichtet: boolean
  modell: string
  kosten: number
  limit: number
  gespraeche: { id: string; titel: string; zeit: string }[]
}
