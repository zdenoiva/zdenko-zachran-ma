# Zdenko, zachráň ma!

**Verzia 2.52** · © 2026 **Zdenko Ivančík**

Nekomerčné použitie je povolené. **Komerčné použitie je možné len s výslovným
súhlasom autora.**

Windows aplikácia na záchranu a opravu diskov. Zameraná na **NTFS** a **FAT32**.
Program sám zistí, čo sa na disku nachádza, a navrhne ďalší krok. Nič nemení bez
potvrdenia.

Ak je Windows PowerShell na počítači zablokovaný (GPO/AppLocker), program sa
prepne do **obmedzeného režimu**: disky načíta cez WMI, čítanie, diagnostika,
skenovanie a záchrana súborov fungujú; oprava zápisom, vymazanie disku a
vytvorenie partície sú dostupné len s PowerShellom.

- GitHub: <https://github.com/zdenoiva/zdenko-zachran-ma>
- Releases: <https://github.com/zdenoiva/zdenko-zachran-ma/releases>
- Stránka na stiahnutie: <https://zdenoiva.github.io/zdenko-zachran-ma/>
- Aktuálna verzia: **2.52**

## Inštalácia alebo prenosné spustenie

- **Prenosná verzia:** `dist\ZachranaDisku.exe`
  - **jeden súbor**, self-contained, nepotrebuje .NET ani inštaláciu
  - skopírujte ho na iný počítač a spustite
  - všetky potrebné natívne knižnice sa rozbalia dočasne automaticky
- **Inštalátor:** `dist\ZachranaDisku-Setup-2.52.exe`
  - po spustení ponúkne dve možnosti:
    - **Nainštalovať do počítača** (Program Files, Štart, odinštalovanie cez
      Nastavenia → Aplikácie)
    - **Spustiť bez inštalácie** – rozbalí `ZachranaDisku.exe` vedľa
      inštalátora (alebo do `%LOCALAPPDATA%\ZachranaDisku\portable`) a hneď
      ho spustí
- Pri prvom spustení program overí prostredie a ponúkne automatické doinštalovanie.

### Aktualizácie
- program pri spustení asynchrónne overí `latest.json`
- ak je dostupná novšia verzia, zobrazí sa lišta s tlačidlom **Aktualizovať**
- tlačidlo priamo stiahne novú verziu a overí SHA256
- **nainštalovaná verzia:** stiahne inštalátor, program sa zavrie, tiho sa
  aktualizuje a spustí sa nová verzia
- **prenosná verzia:** stiahne nový `ZachranaDisku.exe`, po zavretí programu
  prepíše pôvodný súbor a spustí novú verziu
- **ručný inštalátor:** ak aplikácia beží, ponúkne jej ukončenie; bez ukončenia
  inštaláciu nezrealizuje. Tichá aktualizácia ju ukončí automaticky.
- manuálna kontrola: **O programe → Skontrolovať aktualizácie…**

## Čo program vie

### Automatická detekcia
- zobrazí fyzické disky a **všetky partície**, aj bez písmena
- prečíta MBR/GPT, offset a veľkosť partície
- rozpozná **NTFS**, **FAT32**, **exFAT** (len označí), **BitLocker**, **ReFS**,\n  **ext4**, **APFS**, **Btrfs**, **XFS**, **LUKS**, **HFS+** a **ISO9660**;\n  nepodporovaný systém zobrazí menom a zakáže jeho opravu
- pri poškodenom primárnom boot sectore skúsi záložný boot sector
- pri RAW sa opýta: **NTFS / FAT32 / Neviem**; pri „Neviem“ vyskúša oba
  parsery len na čítanie

### Sprievodca
- rýchla diagnostika bez zápisu:
  - NTFS: boot sector, `$MFT`, koreňový adresár, dirty bit, stav Windows
  - FAT32: boot sector, záložný boot sector, FAT1/FAT2, root adresár
  - **S.M.A.R.T.**: vždy počet **dní v prevádzke**; pri probléme vypíše **všetky**
    dôvody naraz (teplota, vadné/nestabilné sektory, opotrebenie, chyby čítania
    aj zápisu) a pri vážnych príčinách aj **„Odporúčaná výmena disku“**
- veľká karta s verdiktom a **jedným odporúčaným krokom**
- **grafická karta stavu disku** vpravo od verdiktu:
  - kruhový ukazovateľ zdravia 0–100 % s hodnotením **Výborný / Dobrý / Pozor / Kritický**
  - teplota, zostávajúca životnosť SSD, hodiny a dni v prevádzke
  - vadné (presunuté), nestabilné a neopraviteľné sektory, chyby média a CRC
  - krátky test čítania (12 × 4 MB, max. 6 s) a jeho rýchlosť v MB/s
  - pri NVMe aj zápis a čítanie v TB a náhradné bloky
- **rýchly test čítania** pri diagnostike disku s partíciou:
  - pomalé čítanie zníži zdravie a odporučí plnú kontrolu povrchu
  - viac ako 15 000 hodín (625 dní) upozorní na zváženie výmeny
  - pri pomalom disku pribudne tlačidlo **Plná kontrola povrchu**
- **SMART problémy sú vysvetlené vľavo**: čo znamenajú, aké sú riziká a čo robiť
  (CRC, sektory, teplota, vek, opotrebenie, náhradné bloky, pomalé čítanie)
- zoznam obsahuje **všetky disky**, aj bez partície (nový, prázdny, RAW, offline):
  - prázdny disk: kontrola povrchu, vytvorenie partície, záchrana súborov
  - offline disk: akcie sú nedostupné (šedé)
  - disk len na čítanie: vytvorenie partície je zablokované
- NVMe: čítanie **SMART/Health log page** priamo cez Windows (rovnaké údaje ako
  CrystalDiskInfo): opotrebenie v %, náhradné bloky, media errors, unsafe shutdowns,
  dátové jednotky prečítané/zapísané
- ATA/SATA: všetky SMART atribúty (5, 9, 12, 174, 187, 190/194, 197, 198, 199,
  231/233, 241/242) a zdravie podľa reálnych chýb
- **USB-SATA mostíky a doku**: priame ATA S.M.A.R.T. čítanie (SCSI ATA PASS-THROUGH)
  funguje aj tam, kde Windows SMART neposkytne — rovnaké atribúty ako v HD Tune;
  pre každý disk v doku sa použije jeho skutočná SCSI adresa (PathId/TargetId/Lun)
  a skutočný model/sériové číslo sa zistí cez ATA IDENTIFY DEVICE;
  ak mostík hlási inú SCSI adresu, program ju nájde podľa modelu disku
  (INQUIRY) a zapamätá si ju
- podporované sú aj špecifické protokoly ASM1352R, JMicron, Sunplus,
  Cypress a Prolific; identita sa skúša aj cez SCSI INQUIRY
- **USB/SMART diagnostika**: O programe → Uložiť USB/SMART diagnostiku…
  (obsahuje VID/PID mostíka, SCSI adresu, protokol a presnú chybu);
  posiela len INQUIRY, VPD 0x80 a ATA PASS-THROUGH, pred spustením varuje
  a beží mimo UI vlákna
- **Povrch**: viac testov súčasne, každý ako karta s vlastnou mapou, logom
  a reportom; na USB mostíku sa rýchlosť súbežných testov delí
- SCSI príkazy sú chránené globálnym zámkom, takže dve inštancie programu
  neposielajú príkazy do toho istého mostíka súčasne; `ZDENKO_NO_SCSI=1`
  ich úplne vypne
- **kontrola povrchu, oprava povrchu a vymazanie disku sú zamknuté** proti
  druhej inštancii programu (zámok `locks\disk-N.lock`)
- ďalšie kroky sa zobrazia podľa výsledku:
  - skopírovať súbory
  - opraviť (`chkdsk`)
  - obnoviť boot sector
  - obnoviť FAT1 z FAT2
  - hĺbková záchrana
  - priradiť dočasné písmeno

### Záchrana súborov (len čítanie)
- **stromová štruktúra**: adresáre sa dajú rozbaľovať, zaškrtávať a zachrániť
- jedno tlačidlo **Zachrániť**; cieľový priečinok si vyberáte vy
- NTFS: MFT, `$FILE_NAME`, runlisty, fragmentácia, `$ATTRIBUTE_LIST`,
  resident/non-resident, sparse, LZNT1, zmazané záznamy
- FAT32: boot sector, FAT1/FAT2, rekurzívne adresáre, LFN aj 8.3,
  zmazané záznamy (`0xE5`), reťazce klastrov, bad clusters, cykly
- ak FAT chýba: súvislé čítanie od prvého klastra (fragmentované súbory
  môžu byť neúplné, program na to upozorní)
- kopírovanie so zachovaním stromu, resume, `.part` súbory
- ak je veľkosť súboru neznáma (0), kontrola veľkosti sa **preskočí a zapíše
  do logu**; súbor sa zachráni
- cieľ musí byť na inom fyzickom disku
- **na zdrojový disk sa nikdy nezapisuje**

### Obraz disku
- **Vytvoriť obraz** v hlavičke: celý disk alebo iba partícia
- `.part` súbor + pokračovanie po prerušení
- neprečítateľné sektory sa nahradia nulami a zapíšu do `.bad.txt`
- **Otvoriť obraz**: program rozpozná GPT/MBR aj partičný obraz
  a ponúkne jeho partície na záchranu

### Obnovenie prístupu
- **je súčasťou Opravy**; samostatné tlačidlo nie je potrebné
- po `chkdsk` program automaticky overí prístup a pri probléme s ACL spustí
  `takeown` + `icacls`
- ak Windows volume nenamontuje (`Access Denied`), program vie:
  - odpojiť a znova pripojiť volume (`mountvol`)
  - priradiť/odobrať dočasné písmeno
  - obnoviť ACL na koreni
- toto je oddelené od `chkdsk`; často práve to vyrieši „Access Denied“

### Hĺbkový NTFS sken
- hľadá `FILE` záznamy priamo na partícii, aj keď je `$MFT` poškodené
- podporuje record size 1024 aj 4096
- použije číslo záznamu z hlavičky alebo z MFT fragment mapy
- rekonštruuje strom z `$FILE_NAME`, osirotené súbory do `__OSIROTENÉ__`
- ukladá **resume index**, takže prerušený sken môže pokračovať
- na extrakciu používa ten istý čítač ako bežný NTFS (LZNT1, sparse, atď.)

### Oprava
- NTFS: záloha metadát + `chkdsk /f /x /v` + `Repair-Volume` + overenie
- **po chkdsk program automaticky overí prístup**; ak je problém v ACL, spustí
  `takeown` + `icacls` a znovu skontroluje
- FAT32: záloha boot sectoru/FAT + obnova boot sectoru zo sektora 6 +
  obnova FAT1 z FAT2 + `chkdsk /f` + overenie
- ak partícia nemá písmeno, program sa pokúsi **dočasne priradiť voľné
  písmeno** cez PowerShell a po oprave ho odoberie
- systémové/recovery partície program odmieta opravovať

### Boot — oprava štartu Windows
- samostatná záložka **Boot** pre celý disk
- detekcia **UEFI/BIOS** a **GPT/MBR**
- UEFI: ESP, `bootmgfw.efi`, `\EFI\Boot\bootx64.efi`, BCD
- BIOS: active partícia, `bootmgr`, MBR boot code, VBR, disk signature
- oprava:
  - UEFI: `bcdboot /f UEFI`
  - BIOS: `bcdboot /f BIOS` + `bootsect /nt60 /mbr`
- pred zápisom sa vždy uloží záloha BCD, boot súborov, MBR a VBR
- **aktuálny systémový disk je pre opravu zablokovaný**; použiť treba iný disk
  alebo WinRE
- voliteľná **konverzia MBR → GPT** cez `mbr2gpt` s kontrolou a varovaním
- pridanie **Windows RE / OEM recovery WIM** do boot menu
- samostatný popis nastavení **BIOS/UEFI** vrátane rizika SATA/RAID/AHCI radičov

### Vymazanie disku (Disk)
- samostatná záložka **Disk**
- **rýchle vymazanie**: odstráni partície a dátové štruktúry; dáta môžu byť
  ešte obnoviteľné
- **úplné prepísanie nulami**: zapíše nuly na celý disk; vhodné pred predajom
  disku, pri SSD odporúčame aj výrobcom dodávaný secure erase
- po vyčistení vie vytvoriť jednu partíciu:
  - **NTFS** alebo **FAT32**
  - **GPT** alebo **MBR**
  - zvolené písmeno alebo automaticky
  - vlastný názov
- **aktuálny systémový disk a disk, z ktorého program beží, sú zablokované**
- pred vymazaním sa vyžaduje potvrdenie textom a zaškrtnutie súhlasu
- pri úplnom prepísaní je viditeľný priebeh a možnosť zrušiť

### Povrch disku (Povrch)
- samostatná záložka **Povrch**
- kompletné čítanie celého disku po blokoch 4 MB
- vizuálna mapa rýchlosti ako HD Tune:
  - veľké farebné štvorce bez čiernych rámikov (1 štvorec ≈ 236 MB podľa veľkosti disku)
  - zelená = OK
  - žltá/oranžová = pomalé bloky
  - červená = chybný blok
- rozsah kontroly **Od bloku / Do bloku**:
  - dá sa začať od ľubovoľného bloku (napr. pokračovať po nedobehnutej kontrole)
  - nová kontrola od bloku 0 vymaže mapu, pokračovanie od iného bloku ju doplní
- výrazné štatistiky: poškodené bloky v %, rýchlosť, pozícia, uplynulý čas a ETA
- počet vadných sektorov, pomalých blokov, rýchlosť a ETA
- možnosť zrušiť kontrolu; namerané výsledky zostanú v mape
- **Uložiť report** do CSV
- **oprava vadných sektorov**:
  - pokus o opakované prečítanie
  - čitateľné dáta sa uložia do záložného súboru
  - sektor sa zapíše späť alebo nulami, aby sa disk pokúsil o preradenie
  - výsledok sa overí čítaním
  - pri SSD nemusí zápis vynútiť fyzické preradenie; použite secure erase

### Protokol a zálohy
- všetky operácie sa logujú do `%LOCALAPPDATA%\ZdenkoZachranMa\logs`
- zálohy metadát: `Dokumenty\ZdenkoZachranMa\zalohy`
- inventár súborov: `Dokumenty\ZdenkoZachranMa\inventar`

### Prvé spustenie a kontrola prostredia
- program pri prvom spustení **ticho overí** Windows 10/11 x64, administrátorské
  práva, PowerShell 5.1, Storage cmdlety, `chkdsk`, `mountvol`, `takeown`,
  `icacls` a `shutdown`
- ak je všetko v poriadku, **žiadne okno sa nezobrazí**
- ak niečo chýba, program to **automaticky doinštaluje** (DISM/SFC) a zobrazí
  len informatívne okno, ktoré sa po úspechu samo zavrie
- všetko sa deje priamo v programe; nie je potrebné nič hľadať na webe
- kontrolu je možné kedykoľvek zopakovať cez **O programe → Skontrolovať prostredie…**

### Systémové súbory Windows (Diagnóza)
- tlačidlo **Skontrolovať systémové súbory (DISM)** spustí
  `DISM /Online /Cleanup-Image /CheckHealth`
- ak DISM nájde poškodenie, program hneď ponúkne opravu
- oprava spustí `DISM /Online /Cleanup-Image /RestoreHealth` a potom
  `SFC /scannow`
- pri požiadavke na reštart program na to upozorní

## Ako to používať

1. Pripojte disk priamo do PC (nie cez hub).
2. Spustite `ZachranaDisku.exe` ako administrátora
   (alebo použite nainštalovanú verziu).
3. V Sprievodcovi vyberte disk/partíciu.
4. Prečítajte si verdikt a odporúčanie.
5. Ak sú dáta dôležité, najprv **Skopírovať súbory** na iný disk.
6. Až potom **Opraviť**.
7. Po oprave sa diagnostika obnoví.

## Zostavenie

Potrebné: Windows 10/11 x64 a .NET 10 SDK.

```powershell
cd NtfsRescue
.\build.ps1
```

Výsledok: `dist\ZachranaDisku.exe` (self-contained, jeden súbor).

Inštalátor (vyžaduje Inno Setup 6):

```powershell
winget install JRSoftware.InnoSetup
.\make-installer.ps1
```

Výsledok: `dist\ZachranaDisku-Setup-2.52.exe`.

## Vydanie novej verzie

1. Zvýšte verziu v `Util/AppInfo.cs`, `NtfsRescue.csproj`, `app.manifest`
   a `installer.iss`.
2. Doplňte `CHANGELOG.md`.
3. Spustite:

```powershell
.\release.ps1
```

Skript:
- postaví prenosnú verziu aj inštalátor,
- vypočíta SHA256 a veľkosti,
- aktualizuje `latest.json`,
- vytvorí alebo aktualizuje GitHub Release `v<verzia>` a nahrá oba súbory.

Potom commitnite a pushnite `latest.json` a `CHANGELOG.md`:

```powershell
git add latest.json CHANGELOG.md
git commit -m "Release v2.52"
git push
```

GitHub Pages publikuje obsah priečinka `docs/`. Stránka číta `latest.json`
priamo z vetvy `main`, takže nová verzia sa na nej zobrazí hneď po pushi.

## Spánok počas testu povrchu

Počas behu testu povrchu appka drží systém zobudený a obrazovku zapnutú
(`SetThreadExecutionState`). Po skončení testu sa stav obnoví. Ak test aj tak
pauzne, skontrolujte na notebooku akciu po zatvorení viečka a v napájaní
„USB selective suspend“.

## Test bez disku

```powershell
dotnet .\bin\Debug\net10.0-windows\ZachranaDisku.dll --selftest
type $env:TEMP\ZdenkoZachranMa-selftest.log
```

## Testovacia matica

```powershell
# základné testy na disku 1 a písmene D
.\test-matrix.ps1 -Disk 1 -Letter D

# aj dočasný VHDX test diskpartu (spúšťajte ako administrátor)
.\test-matrix.ps1 -IncludeVhd
```

Výsledok sa uloží do `dist\test-matrix-<dátum>.md`. Matica overí prostredie,
selftest, UI smoke, katalóg, diagnostiku, režim bez PowerShellu, boot analýzu
a voliteľne celý zápisový sled `clean → GPT → partícia → formát` na dočasnom
VHDX, ktorý sa na konci odpojí a zmaže.

## Secure erase – detekcia a test

```powershell
# len čítanie: zistí ATA Security / NVMe Sanitize / Format NVM
.\dist\ZachranaDisku.exe --erase-probe

# suchý test konkrétneho disku (overí sériové číslo, nič nemaže)
.\dist\ZachranaDisku.exe --erase-test 1 --serial W3808ZLZ --confirm W3808ZLZ

# štandardné vymazanie disku (diskpart clean/format; NIE ATA Secure Erase)
.\dist\ZachranaDisku.exe --erase-test 1 --serial W3808ZLZ --confirm W3808ZLZ --execute

# ATA Secure Erase (len priame SATA; USB mostíky ho často odmietnu)
.\dist\ZachranaDisku.exe --ata-secure-erase 1 --serial W3808ZLZ --confirm W3808ZLZ --enhanced
```

`--erase-probe` zapíše `ZdenkoZachranMa-erase-probe.json` a `.md` do `%TEMP%`.
`--erase-test` bez `--execute` je vždy len plán. ATA Secure Erase je
experimentálne; NVMe Sanitize/Format NVM sa zatiaľ len deteguje.

Pri USB mostíku ASMedia ASM1153 test ukázal
`ILLEGAL REQUEST / INVALID FIELD IN CDB` — mostík ATA Security príkaz
neprepustí. Na secure erase použite priame SATA pripojenie.
ATA Secure Erase je stále experimentálne: používajte len na testovací disk.

Testuje NTFS boot sector, runlist, MFT záznam s fixupom, LZNT1 a syntetický
FAT32 obraz. Nepotrebuje administrátora a nepristupuje k fyzickému disku.

## Čo program zatiaľ neobsahuje

- **zápis opravy `$MFT` record 0** — hĺbkový sken je hotový, samotný zápis
  je pripravený na ďalšiu fázu (vyžaduje veľmi opatrné testovanie)
- **exFAT záchrana** — zatiaľ len detekcia
- **carving** (PhotoRec a pod.) — kvôli licenciám sa nepoužíva
- **GPL/AGPL/CPL nástroje** — nepoužívajú sa

## Použité nástroje a autori

- **Windows chkdsk** — Microsoft
- **PowerShell Storage cmdlets** — Microsoft (dočasné písmeno, stav volume)
- **rust-ntfs-recover** (0BSD) — inšpirácia pre algoritmus hĺbkového NTFS skenu, autor **mjgil-rust**
- **baize** (MIT) — inšpirácia pre trojvrstvový koncept, autor **karminski**
- **Microsoft FAT specification** — verejná dokumentácia pre FAT32 parser
- vlastný kód — **Zdenko Ivančík**

Nepoužité: TestDisk/PhotoRec (GPL), RecuperaBit (GPL), The Sleuth Kit (CPL),
ntfs-3g (GPL), dfir_ntfs (GPL), dissect.ntfs (AGPL), ntfstool (MIT, voliteľný).

Licenčné texty tretích strán: `THIRD_PARTY_NOTICES.md`.

## Upozornenie

Program pracuje s diskovými zariadeniami a pri oprave zapisuje do metadát.
Používate ho na vlastné riziko. Pred opravou si vždy skopírujte dôležité dáta.
Záchrana má zmysel len dovtedy, kým sa prepísané dáta neprepíšu inými.










































