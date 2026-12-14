# Zdenko, zachráň ma! — changelog

## [2.55] - 2026-12-14

- **Oprava falošného BitLockeru na diskoch so serverovou recovery partíciou**:
  - aplikácia používala GPT GUID `DE94BBA4-06D1-4D40-A16A-BFD50179D6AC`
    na detekciu BitLockeru, ale ten patrí **Recovery** partícii;
  - na RAID 1 diskoch zo servera preto záložka Disk hlásila BitLocker,
    hoci data boli normálne NTFS;
  - BitLocker sa teraz rozpoznáva podľa `-FVE-FS-` v boot sectore alebo
    podľa typu partície s textom „BitLocker“, nie podľa Recovery GUID.
- Pridané testy:
  - Recovery GPT typ sa nezamieňa s BitLockerom,
  - recovery partícia s NTFS boot sectorom sa načíta ako NTFS.
- Build, selftest a uismoke prešli.

## [2.54] - 2026-12-03

- **Audit všetkých akcií Sprievodcu**:
  - `Skopírovať súbory`, `Hĺbková záchrana`, `Skúsiť NTFS/FAT32` otvoria
    zdroj a načítajú zoznam súborov; kopírovanie si vyžaduje cieľ, preto sa
    nespúšťa naslepo.
  - `Opraviť`, `Obnoviť boot sector`, `Obnoviť FAT1 z FAT2`, `Priradiť písmeno`
    sa spúšťajú priamo s potvrdením.
  - `Plná kontrola povrchu` a `Záchrana sektorov` vyberú disk a spustia akciu.
  - **`Vytvoriť partíciu`** už nielen prepne záložku: vyberie správny disk,
    nastaví rýchle vyčistenie + vytvorenie jednej partície a otvorí štandardné
    potvrdenie; po potvrdení operáciu hneď spustí.
- Opravené je aj čakanie na načítanie zoznamu diskov v záložke Disk.
- Build, selftest, uismoke a kontrola `SurfaceScan` cez `--uishot` prešli.

## [2.53] - 2026-12-03

- **Akcia „Plná kontrola povrchu“ zo Sprievodcu už nielen prepne záložku**:
  - počká až 8 s, kým sa cieľový disk objaví v zozname;
  - vyberie správny disk v záložke Povrch;
  - nastaví celý rozsah a **automaticky spustí test**;
  - to isté platí pre „Záchranu sektorov“.
- **Výber disku v záložke Disk** je tiež odolný voči pretekom:
  - `SelectDiskNumberAsync` čaká a v prípade potreby znovu načíta zoznam;
  - akcia „Vytvoriť partíciu“ už vyberie správny disk.
- Opravené preteky pri asynchrónnom načítaní zoznamu diskov.
- Overené cez `--uishot --wizarddisk 1 --wizardaction SurfaceScan`:
  Povrch mal vybraný disk 1 a test sa spustil.
- Build, selftest a uismoke prešli.

## [2.52] - 2026-12-03

- **Test povrchu už nezastaví vypnutie obrazovky**:
  - počas behu testu appka drží systém zobudený a obrazovku zapnutú cez
    `SetThreadExecutionState`;
  - po skončení všetkých testov sa stav obnoví;
  - pri viacerých súbežných testoch sa používa počítadlo;
  - pri zatvorení programu sa power request uvoľní.
- Týka sa to aj „Záchrany sektorov“ a automatickej opravy po skene.
- Ak test pauzne aj tak, na notebooku skontrolujte akciu po zatvorení viečka
  a „USB selective suspend“ v napájaní.
- Overené: selftest (`PowerKeepAwake`), build a uismoke.

## [2.51] - 2026-12-03

- **ATA Secure Erase – prvý reálny pokus**:
  - nový CLI `--ata-secure-erase <disk> --serial <SN> --confirm <SN> [--enhanced]`;
  - `SECURITY ERASE PREPARE` + `SECURITY ERASE UNIT` cez ATA PASS-THROUGH
    (SAT12, SAT16-PIO, SAT16-DMA, enhanced aj normal fallback);
  - guard: presná zhoda sériového čísla, systémový/RAID/BitLocker disk sa odmietne;
  - preklady sense kódov (napr. `72/05/24` = INVALID FIELD IN CDB).
- **Reálny USB test**: ASMedia ASM1153 odmietol ATA Security príkaz
  (`ILLEGAL REQUEST / INVALID FIELD IN CDB`). Disk zostal nedotknutý a čitateľný.
  Secure erase teda potrebuje **priame SATA**, nie tento USB mostík.
- Štandardné vymazanie cez USB funguje: disk 1 ST1000LM014-1EJ164
  (SN `W3808ZLZ`) → GPT + NTFS `D:` `ZDENKO TEST`.
- Overené: selftest, test matrix 10/10, reálne quick erase, bezpečné zlyhanie
  ATA Secure Erase bez poškodenia disku.

## [2.50] - 2026-12-03

- **Secure erase probe (len čítanie)**:
  - ATA: Security feature set, enhanced erase, locked/frozen stav;
  - NVMe: Identify Controller, `FNA` a `SANICAP` – Format NVM / crypto / block /
    overwrite;
  - výstup do `ZdenkoZachranMa-erase-probe.json` a `.md`.
- **`--erase-test`**:
  - suchý test overí cieľový disk a sériové číslo;
  - `--execute` vykoná štandardné vymazanie aplikácie (diskpart clean/format
    alebo zápis núl) až po presnej zhode `--serial` a `--confirm`;
  - **ATA Secure Erase / NVMe Sanitize sa zatiaľ nevykonáva**, len deteguje.
- **Oprava zaseknutia NVMe probe**: systémový disk sa neprobeuje a NVMe
  Identify už nepoužíva problematickú query-property cestu.
- **Reálny test na USB disku**: ST1000LM014-1EJ164, SN `W3808ZLZ` –
  quick erase → GPT + MSR + nová NTFS partícia `D:` s labelom `ZDENKO TEST`.
- Testovacia matica obsahuje aj `Secure erase probe`.
- Overené: probe, dry-run, ostré vymazanie a následné overenie disku.

## [2.49] - 2026-12-02

- **Locale-safe diagnostika**:
  - dirty bit sa číta priamo cez `FSCTL_IS_VOLUME_DIRTY` namiesto parsovania
    anglického výstupu `fsutil`;
  - výsledok `chkdsk` sa vyhodnocuje podľa exit kódu, nie podľa textu
    „Errors found“;
  - Windows RE sa rozpozná podľa exit kódu a viacjazyčných slov
    (slovensky, česky, nemecky, francúzsky, poľsky, maďarsky, taliansky,
    španielsky).
- **Viacjazyčné rozpoznávanie** v `diskpart` a `DISM/SFC` (nemecké, francúzske,
  poľské, maďarské, české, talianske a španielske chybové texty).
- **Nová testovacia matica** `test-matrix.ps1`:
  - overí prostredie, jazyk, WMI, diskpart, PowerShell a administrátorské práva;
  - spustí selftest, UI smoke, katalóg, diagnostiku, režim bez PowerShellu a
    boot analýzu;
  - voliteľne `-IncludeVhd` otestuje celý zápisový sled na dočasnom VHDX;
  - výsledok uloží do `dist\test-matrix-<dátum>.md`.
- `--diskparttest <n>` je testovací príkaz, ktorý formátuje **len virtuálny
  disk** (VHD/VHDX), inak ho odmietne.
- Overené: matica 9/9 vrátane VHDX zápisu; `--selftest` aj `--diagnosedisk`.

## [2.48] - 2026-12-02

- **Zápisové operácie už nepotrebujú PowerShell**:
  - offline/online disk, `clean`, `convert`, vytvorenie partície, formát a
    priradenie písmena idú cez `diskpart.exe`
  - oprava povrchu a vymazanie disku tak fungujú aj v obmedzenom režime
    bez PowerShellu
  - pri GPT sa vyberie najväčšia dátová partícia, aby sa neformátoval 16 MB
    MSR priestor
- **Obmedzený režim je plnohodnotnejší**: povolená je kontrola povrchu,
  záchrana sektorov, vymazanie disku a vytvorenie partície; obnovenie ACL a
  `Repair-Volume` môžu zostať nedostupné.
- `diskpart.exe` je doplnený do kontroly systémových nástrojov.
- Overené na dočasnom VHDX: `clean` → `convert gpt` → partícia → NTFS formát
  → písmeno, cez skutočný `DiskPartRunner` (bez PowerShellu).
- Overené: `--nopowershell --catalog`, `--diagnosedisk` a UI screenshoty
  Disk/Povrch v obmedzenom režime.

## [2.47] - 2026-12-02

- **Boot oprava je chránená pred BitLockerom**: ak je Windows na BitLocker
  zväzku, oprava bootu, pridanie recovery položky aj konverzia MBR→GPT sú
  zablokované s vysvetlením. Pred opravou treba BitLocker pozastaviť
  (`manage-bde -protectors -disable C: -rb`) a po oprave ho znova zapnúť.
- **Secure Boot v boot analýze**: program zobrazí, či je Secure Boot zapnutý,
  vypnutý alebo neznámy; `--bootcheck` ho vypisuje spolu s firmware a režimom.
- V obmedzenom režime bez PowerShellu boot analýza funguje ďalej (firmware a
  Secure Boot môžu byť neznáme), boot oprava cez `bcdboot`/`bcdedit` zostáva
  dostupná.
- Overené: `--bootcheck D` v normálnom aj `--nopowershell` režime.

## [2.46] - 2026-12-02

- **Fallback enumerácie cez WMI**: ak je Windows PowerShell zablokovaný
  (GPO/AppLocker) alebo zlyhá, disky a partície sa načítajú cez
  `root\Microsoft\Windows\Storage` bez `powershell.exe`.
  - nová závislosť `System.Management` 10.0.0 (MIT)
  - rozpoznanie NTFS/FAT32/BitLocker/ReFS a cudzích filesystémov funguje aj
    v tomto režime
  - veľkosť sektora sa berie z WMI (`LogicalSectorSize`)
- **Obmedzený režim len na čítanie**:
  - ak PowerShell chýba, aplikácia zobrazí žltý banner a v hlave okna
  - čítanie, diagnostika, SMART, skenovanie povrchu a záchrana súborov fungujú
  - oprava zápisom, vymazanie disku a vytvorenie partície sú zablokované
    v UI aj v službách s jasným vysvetlením
  - `--nopowershell` vynúti tento režim na testovanie
- **Rýchly test PowerShellu**: `PowerShellProbe` zistí blokovanie do 8 s a
  výsledok si zapamätá, takže aplikácia nečaká 30 s na každý príkaz.
- **Čestné S.M.A.R.T. pri RAID/VMD/Storage Spaces**: ak per-disk SMART nie je
  dostupný, Sprievodca to vysvetlí a neponúka falošnú opravu.
- Kontrola prostredia už nevyžaduje PowerShell, ak je dostupný WMI fallback;
  povinné zostávajú len systémové nástroje a administrátorské práva.
- Overené: `--selftest`, `--uismoke`, `--nopowershell --catalog`,
  `--nopowershell --diagnosedisk 1`, `--nopowershell --checkenv` a UI
  screenshoty Disk/Povrch v obmedzenom režime.

## [2.45] - 2026-12-02

- **Detekcia ReFS a cudzích filesystémov**:
  - nové rozpoznanie **ReFS**, **ext2/3/4**, **APFS**, **Btrfs**, **XFS**,
    **LUKS**, **HFS+** a **ISO9660**
  - nepodporovaný systém sa už nezobrazuje ako RAW; katalóg aj Sprievodca
    vypíšu jeho skutočný názov
  - pre nepodporovaný systém sa neponúka „Skúsiť NTFS/FAT32“ ani oprava
- **Write guard pre všetky zápisy**:
  - povrchová oprava je zablokovaná pri BitLocker/LUKS, ReFS a cudzích
    filesystémoch, ATA Security, virtuálnych diskoch, RAID a Storage Spaces
  - vymazanie je zablokované pri virtuálnych diskoch, RAID a Storage Spaces;
    pri BitLocker/LUKS a cudzích systémoch vyžaduje výslovné upozornenie
  - guard je v UI aj v službách `SurfaceRepairService` a `DiskEraser`
- **4Kn sektory**:
  - sken povrchu, oprava aj vymazanie používajú `LogicalSectorSize` disku
    namiesto pevných 512 B
  - priamy čítač a zápis dodržiavajú veľkosť sektora 512/4096 B
- **ATA Security / SED**: pri USB diskoch sa z IDENTIFY DEVICE načíta stav
  ATA Security (zapnuté/zamknuté/frozen); pri zapnutom zabezpečení je
  povrchová oprava zablokovaná.
- **Podpisový kanál**: `sign.ps1` podpíše EXE aj inštalátor, ak je dostupný
  certifikát a `signtool`; bez certifikátu build pokračuje s upozornením.
- Overené: `--selftest` (detekcia ReFS/APFS/XFS/LUKS/ext4/Btrfs/HFS+/ISO9660,
  ReFS obraz, zablokovanie opravy) a `--uismoke`.

## [2.44] - 2026-12-02

- **Sprievodca je scrollovateľný**:
  - obsah karty je v `AutoScroll` kontajneri, takže dlhá karta (S.M.A.R.T.
    nálezy + záchrana sektorov + rady) sa už neodrezáva
  - koleso myši posúva obsah aj vtedy, keď je kurzor nad textom karty
  - tlačidlá akcií a spodná poznámka sú dosiahnuteľné scrollovaním
- Netreba roztiahnuť okno; stačí scrollovať.

## [2.43] - 2026-12-02

- **Oprava pretekov pri „Záchrane sektorov“**:
  - záložka Povrch sa načítavala asynchrónne; akcia mohla vyhodnotiť
    „disk sa v zozname nenašiel“ skôr, než bol zoznam hotový
  - `EnsureLoadedAsync` teraz zdieľa práve prebiehajúce načítanie
  - `StartRecoveryAsync` čaká až **8 s** a medzitým skúša znovu načítať
    zoznam, kým sa disk objaví
  - hláška sa zobrazí až po vypršaní tohto času

## [2.42] - 2026-12-02

- **Nová akcia v Sprievodcovi: „Záchrana sektorov…“** pre HDD s nestabilnými
  alebo neopraviteľnými sektormi:
  - najprv spustí **plný sken povrchu celého disku** (len čítanie)
  - po skene ponúkne opravu vadných sektorov
  - oprava je drevitalize-style: viacnásobné čítanie, záloha čitateľných dát,
    zápis späť (disk ich preradí), overenie; nečitateľné sektory prepíše nulami
  - disk sa počas zápisu dočasne odpojí, potom sa vráti online
- Akcia sa neponúka pre SSD/NVMe, BitLocker ani systémový disk; pri systémovom
  a spúšťacom disku je zakázaná.
- Pred akciou program výslovne upozorní: najprv skopírovať dôležité súbory,
  nečitateľné sektory sa nedajú zachrániť a disk sa môže zhoršiť.
- Overené: `--diagnosedisk 1` hlási akcie
  `CopyFiles, RecoverUnstable, Repair, DeepScan`.

## [2.41] - 2026-12-02

- **Automatické obnovenie zoznamu po pripojení/odpojení USB disku**:
  - appka reaguje na `WM_DEVICECHANGE` a po 1,5 s obnoví zoznam diskov,
    záložku Povrch aj záložku Disk
  - už netreba ručne klikať „Obnoviť zoznam“ po zapojení disku
- Overené: WD1600HLFS cez ASMedia ASM1153 sa v katalógu zobrazí ako
  `WDC WD1600HLFS-60G6U2` s D: a E: (reálny model cez ATA IDENTIFY).
- BitLocker rozpoznanie z 2.40 zostáva.

## [2.40] - 2026-12-02

- **BitLocker sa už nezobrazuje ako RAW**:
  - zväzok sa rozpozná podľa GPT typu
    `DE94BBA4-06D1-4D40-A16A-BFD50179D6AC` alebo podľa signatúry `-FVE-FS-`
  - v zozname je `BitLocker`, karta hlási „BitLocker — šifrovaný zväzok“
  - program už neponúka „Skúsiť NTFS“ ani „Skúsiť FAT32“ — na zašifrovanom
    zväzku nemajú zmysel a mohli by poškodiť dáta
  - dáta sú čitateľné len po odomknutí BitLockeru vo Windows (heslo alebo
    recovery kľúč); program ich nevie dešifrovať
- Self-test overuje rozpoznanie `-FVE-FS-` signatúry.

## [2.39] - 2026-11-22

- **Sprievodca: farba karty podľa horšieho z NTFS a S.M.A.R.T.**
  - súborový systém OK + S.M.A.R.T. Good → zelená
  - súborový systém OK + S.M.A.R.T. Pozor → jantárová
  - S.M.A.R.T. Kritický alebo odporúčaná výmena → červená
  - titulok zostáva „Súborový systém je čitateľný“; nad detailmi je poznámka
    „S.M.A.R.T. Pozor — pozri vpravo.“ alebo „S.M.A.R.T. Odporúčaná výmena…“
  - keď je súborový systém čitateľný, ikona je „!“ (nie „✕“), aby nevyzeralo,
    že je poškodený NTFS
- Príklad: 2 presunuté sektory → karta už nie je zelená, ale červená
  s upozornením na výmenu.

## [2.38] - 2026-11-22

- **Windows HealthStatus už neovplyvňuje ani odporúčanie výmeny**:
  - zostáva len ako textová poznámka v nálezoch (napr. „stav Warning“)
  - skóre ani „Odporúčaná výmena disku“ sa podľa neho neriadi
  - dôvod: `MSFT_PhysicalDisk.HealthStatus` je verdikt Windows Storage,
    nie atribút disku; pri USB mostíkoch býva generický
- `OperationalStatus` (OK/Offline) zostáva ako prevádzkový stav.

## [2.37] - 2026-11-22

- **Nové váhy zdravia disku**:
  - presunuté sektory (5): **−25** (predtým −10)
  - nestabilné sektory (197): **−35** (predtým −25)
  - neopraviteľné sektory (198): **−45** (predtým −25)
- **Windows Health (Healthy/Warning/Unhealthy) už neovplyvňuje skóre** —
  zostáva len ako textová informácia. Dôvod: nie je to atribút disku.
- Príklad: disk s 2 presunutými sektormi a 1 CRC má teraz
  `100 − 25 − 3 = 72 %` (Pozor), predtým 87 % (Dobrý).
- Odporúčanie výmeny sa nemení: akýkoľvek presunutý/nestabilný/neopraviteľný
  sektor alebo chyba média ho stále spustí.

## [2.36] - 2026-11-22

- **Karty testov v Povrchu**:
  - výška karty sa počíta z obsahu a DPI (namerané 254 px kompaktná,
    747 px rozbalená pri 125 %), takže spodné tlačidlá sú viditeľné
  - mapa má 1 px rámik, aby bol celý pruh viditeľný aj pred skenovaním
- **Akcie aj v hlavičke karty**: počas behu `Stop`, po skene `Report`,
  pri vadných sektoroch `Oprava` — viditeľné bez scrollovania
- **Prvý test sa otvorí v detaile** ako doteraz; pridaním druhého testu sa
  prvý zbalí a zobrazí sa spoločný prehľad všetkých kariet
- `Zastaviť všetko` v toolbare a `Stop` v hlavičke karty zostávajú.
- Overené: `--surfacecard` (DPI 120, výšky 254/747), self-test, UI smoke.

## [2.35] - 2026-11-22

- **Oprava kariet testov v Povrchu**:
  - karta sa už nekreslí na pevnú výšku; počíta sa z obsahu a DPI, takže
    sú vidieť mapa, metriky, log aj všetky tlačidlá
  - `Detail` znovu funguje aj po zmene veľkosti okna/DPI
- **Zastavenie testu je vždy dostupné**:
  - v hlavičke karty je tlačidlo **Stop** počas behu testu
  - v toolbare je **Zastaviť všetko**
  - pôvodné tlačidlá (Zastaviť, Detail, Report, Oprava, Odstrániť) sú
    v spodnej časti karty
- **Falošné vadné sektory pri nepripravenom boxe**:
  - ak čítanie zlyhá s chybou 21 (zariadenie nie je pripravené), test sa
    **okamžite ukončí** s jasnou hláškou; predtým označil každý sektor
    bloku ako vadný (napr. 8 miliónov)
  - po 32 chybných blokoch za sebou sa test tiež ukončí
- Pred spustením testu sa disk prebudí; pri chybe 21 sa raz skúsi reset USB
  mostíka. Ak PnP reset hlási „pending reboot“, treba box odpojiť a pripojiť
  alebo reštartovať PC.
- Overené: `--surfacetest` na zaseknutom EVOLVEO vráti `chyba 21` okamžite
  namiesto miliónov vadných sektorov; `--surfacecard` má výšku 229/722 px
  a tlačidlá sa zmestia; self-test a UI smoke prechádzajú.

## [2.34] - 2026-11-22

- **Záložka Povrch: viac testov súčasne, každý ako vlastná karta**
  - `Spustiť test` pridá test pre zvolený disk a rozsah; testy bežia nezávisle
  - každá karta má vlastný priebeh, rýchlosť, ETA, mapu, štatistiky, log,
    report a opravu vadných sektorov
  - `Detail` rozbalí plnú mapu, metriky, legendu a protokol priamo v karte;
    ostatné karty zostanú kompaktné a vidno ich naraz
  - `Zastaviť` ukončí len daný test; `Odstrániť` a `Vyčistiť dokončené`
    spravujú karty
  - ten istý disk nemôže mať dva testy; pri dokončenom teste sa ponúkne náhrada
  - pri druhom USB teste program upozorní, že súbežné testy na USB mostíku
    sa delia o rýchlosť (môže byť približne polovičná)
- Jeden 200 ms timer obnovuje všetky karty; skenovanie už nevolá UI pri každom
  bloku. Každý test má vlastný `DiskLock`.
- `AppState.Busy` je teraz počítadlo; automatický reset USB mostíka sa preskočí,
  kým beží akýkoľvek test povrchu alebo vymazanie.
- Overené: build, self-test, UI smoke. Funkčný test viacerých kariet na reálnych
  diskoch je na používateľovi.

## [2.33] - 2026-11-22

- **Nájdená a vyriešená príčina EVOLVEO / ASM1352-PM**:
  - firmvér boxu po prijatí ASM vendor príkazov prepne mostík do režimu
    `ASMT ASM1352-PM` a disk prestane hlásiť médium
  - po nečinnosti box navyše vypne SATA port; čítanie vráti
    `read 21` (ERROR_NOT_READY), kým sa USB zariadenie znova nenájde
- **Bežná cesta SMART už ASM príkazy neposiela**:
  - poradie je `SAT12`, `SAT16`, JMicron, Sunplus, Cypress, Prolific
  - ASM1352 varianty sú len na explicitné zapnutie `ZDENKO_ASM1352=1`
- **Automatický reset USB mostíka**:
  - keď je čítanie sektora 0 s chybou 21, program resetuje USB zariadenie
    (`pnputil /restart-device`) a po 5 s skúsi SMART znova
  - počas kontroly/opravy/vymazania sa reset nespúšťa (`AppState.Busy`)
  - dá sa vypnúť `ZDENKO_NO_USBRESET=1`
- Overené na EVOLVEO + WD5000AAKX: 17 atribútov, 1 533 h, 41 °C, 1 CRC,
  zdravie 94 % — SMART sa načíta aj po predošlom zaseknutí boxu.
- Platí: `INQUIRY`, `VPD 0x80`, `ATA PASS-THROUGH`; varovanie pred diagnostikou,
  zámok SCSI a `ZDENKO_NO_SCSI=1`.

## [2.32] - 2026-11-22

- **START STOP UNIT pri „device not ready“**:
  - diagnostika z 2.31 ukázala `Prebudenie disku: read 21` — Windows error 21
    znamená „zariadenie nie je pripravené“
  - ak čítanie sektora 0 zlyhá s touto chybou, program pošle štandardný SCSI
    príkaz `START STOP UNIT` (0x1B, Start=1) a čítanie zopakuje
  - výsledok sa zapíše do diagnostiky (`OK po START UNIT (512 B)`)
  - bez dátového prenosu sa `DataIn` korektne nastaví na 0
- Overené: build, self-test, UI smoke; čítanie SMART cez AXAGON po prebudení
  funguje (WD5000AAKX, 17 atribútov, 1 531 h, 38 °C, 0 vadných sektorov).
- Platí: len `INQUIRY`, `VPD 0x80`, `ATA PASS-THROUGH` a `START STOP UNIT`,
  varovanie pred diagnostikou, zámok SCSI a `ZDENKO_NO_SCSI=1`.

## [2.31] - 2026-11-22

- **Prebudenie disku pred čítaním SMART**:
  - pred SMART/IDENTIFY sa prečíta 512 bajtov zo sektora 0, rovnako ako to
    robí CrystalDiskInfo (`WakeUp`)
  - 3,5" disk, ktorý je v spánku, dovtedy hlásil `medium not present`
    (SCSI ASC 0x3A), hoci bol prítomný a zdravý
  - toto je najpravdepodobnejšia príčina, prečo SMART nešiel z EVOLVEO boxu,
    kým HD Tune a CrystalDiskInfo ho načítali
  - diagnostika vypisuje výsledok prebudenia (`Prebudenie disku: OK (512 B)`)
- Overené na AXAGONE s WD5000AAKX: SMART načítaný (17 atribútov, 1 531 h,
  38 °C, 0 presunutých sektorov).
- Platí naďalej: len `INQUIRY`, `VPD 0x80` a `ATA PASS-THROUGH`, varovanie pred
  diagnostikou, zámok SCSI a `ZDENKO_NO_SCSI=1`.

## [2.30] - 2026-11-22

- **ASM1352R / ASM1352-PM: ďalšie varianty ATA príkazov**
  - doplnené 16-bajtové ATA PASS-THROUGH s rezervovaným protokolom `0x0D`
    (SATA port 0) a `0x0E` (SATA port 1)
  - skúšajú sa aj varianty s `CK_COND` (`0x2E`), ktoré niektoré firmvéry vyžadujú
  - ak mostík v `INQUIRY` hlási `ASM1352`, skúšajú sa tieto varianty prvé
- **Diagnostika vypisuje Windows deskriptor disku** (`IOCTL_STORAGE_QUERY_PROPERTY`):
  vendor, produkt, revíziu, sériové číslo a zbernicu tak, ako ich vidí Windows.
  Je to bezpečné volanie bez SCSI príkazov a ukáže, či Windows vidí `WDC`
  alebo `ASM1352-PM`.
- Diagnostika vypisuje aj `INQUIRY` produkt mostíka a všetky skúšané adresy.
- Platí naďalej: len `INQUIRY`, `VPD 0x80` a `ATA PASS-THROUGH`, varovanie pred
  spustením, zámok SCSI a `ZDENKO_NO_SCSI=1`.

## [2.29] - 2026-11-22

- **Opravené hľadanie správneho disku za USB mostíkom**:
  - diagnostika z 2.28 ukázala, že na adrese `0/0/0` odpovedá samotný mostík
    (`ASMT ASM1352-PM`), kým Windows má na tom istom `PhysicalDrive` disk
    `WDC WD5000AAKX`
  - program teraz vyskúša okolité adresy (LUN 0–3, Target 0–1, Path 0–1),
    cez `INQUIRY` ich porovná s modelom disku a vyberie tú, ktorá naozaj
    patrí disku
  - nájdená adresa sa zapamätá, takže ďalšie čítanie SMART je rýchle
  - pri diagnostike sa testuje len nájdená adresa, aby sa do mostíka
    neposielali zbytočné príkazy
- Diagnostika naďalej posiela len `INQUIRY`, `VPD 0x80` a `ATA PASS-THROUGH`;
  pred spustením varuje a beží mimo UI vlákna.
- Zámok SCSI, `ZDENKO_NO_SCSI=1` a zámok disku pre kontrolu/opravu/vymazanie
  zostávajú z 2.26–2.28.

## [2.28] - 2026-11-22

- **Oprava priameho ATA čítania pre USB mostíky**:
  - poradie variantov je teraz ako v CrystalDiskInfo: najprv štandardné SAT-12
    (`A1 08 0E`), potom SAT-16, ASM1352R, JMicron, Sunplus, Cypress a Prolific
  - opravené flagy 12-bajtového CDB (`0E` namiesto `2E`)
  - opravená štruktúra `SCSI_PASS_THROUGH` (`DataBufferOffset` je `ULONG_PTR`),
    takže funguje aj záložná ne-direct cesta (predtým vracala chybu 1306)
  - SMART sa skúsi aj vtedy, keď Windows o disku nehlási nič
    (predtým sa v takom prípade priame ATA čítanie vôbec nespustilo)
  - skúšanie variantov má časový rozpočet, aby sa UI nezablokovalo
- **Disky, ktoré `Get-Disk` vynechá** (prázdny, RAW, offline), sa dopĺňajú
  z `Win32_DiskDrive` — zobrazia sa v Sprievodcovi, v zozname diskov aj
  v diagnostike a načíta sa im SMART.
- **Bezpečnosť pri diagnostike**:
  - diagnostika posiela len `INQUIRY`, `VPD 0x80` a `ATA PASS-THROUGH`;
    rizikové `REPORT LUNS`, `VPD 0x83`, `VPD 0x00` a `READ CAPACITY` sa už neposielajú
  - pred spustením je varovanie, že na chybnom USB mostíku môže systém spadnúť
  - diagnostika beží mimo UI vlákna
  - globálny zámok `Local\ZdenkoZachranMa-scsi` bráni tomu, aby dve inštancie
    programu posielali SCSI príkazy do toho istého mostíka súčasne
  - núdzový vypínač `ZDENKO_NO_SCSI=1` vypne všetky priame SCSI/ATA príkazy
- Diagnostika navyše vypisuje reťazec PNP zariadení (VID/PID mostíka),
  SCSI adresu, INQUIRY, VPD 0x80, výsledok každého CDB variantu a SCSI chybu.

## [2.27] - 2026-11-22

- **Ďalšie USB mostíky pre SMART a identitu**:
  - Cypress (vendor CDB `24 24 00 BE …`)
  - Prolific (vendor CDB `D8 15 …`)
  - doplnené k ASM1352R, JMicron, Sunplus a štandardnému SAT
  - pridaný fallback cez klasické `SCSI_PASS_THROUGH` (nie direct), ktoré
    niektoré USB ovládače vyžadujú
- **Diagnostika USB/SMART priamo v programe**:
  - **O programe → Uložiť USB/SMART diagnostiku…**
  - report obsahuje Windows PnP, USB VID/PID, SCSI adresu, INQUIRY, ATA IDENTIFY,
    použitý protokol, SMART atribúty a presnú SCSI chybu
  - rovnaký report sa dá vytvoriť cez `ZachranaDisku.exe --usbdiag`
    (súbor `%TEMP%\ZdenkoZachranMa-usbdiag.txt`)
- Zámok disku z 2.26 zostáva: kontrola povrchu, oprava povrchu a vymazanie
  sú chránené proti druhej inštancii programu.

## [2.26] - 2026-11-22

- **Univerzálnejšie S.M.A.R.T. a identifikácia pre USB doku/klonovací box**:
  - ASM1352R: ATA PASS-THROUGH(12) s protokolom `0x0D` pre SATA port 0
    a `0x0E` pre SATA port 1 (výber podľa LUN)
  - JMicron: vendor CDB `DF 10 …` pre SMART aj IDENTIFY
  - Sunplus: vendor CDB `F8 00 22 10 …`
  - štandardné SATA PASS-THROUGH ostáva ako záloha
  - identita sa skúša cez ATA IDENTIFY a potom cez SCSI INQUIRY (VPD 0x80)
  - do logu sa zapisuje, ktorý protokol uspel (`85/08`, `A1/1A`, …)
- **Zámok disku počas kontroly povrchu, opravy povrchu a vymazania**:
  - medziprocesový zámok `%LOCALAPPDATA%\ZdenkoZachranMa\locks\disk-N.lock`
  - druhá inštancia programu dostane jasnú hlášku, že disk sa práve používa
  - zámok sa uvoľní po dokončení, zrušení alebo chybe; po páde procesu
    ho uvoľní Windows
- Overené: AXAGON ADSA-DC (dva disky, SMART + reálne SN), zámok medzi
  dvoma spustenými procesmi (druhý `acquired=False`).

## [2.25] - 2026-11-21

- **Každý SMART problém je teraz vysvetlený vľavo v Sprievodcovi** — čo znamená,
  aké sú riziká a čo robiť:
  - CRC chyby prenosu (kábel/port/mostík)
  - presunuté, nestabilné a neopraviteľné sektory
  - chyby média, neopravené chyby čítania/zápisu
  - vysoká teplota, vek disku, opotrebenie SSD, náhradné bloky
  - pomalý rýchly test čítania
- **CRC chyby sa už nezamlčia**: pribudnú do upozornenia a karty
  („chyby CRC: 1 – skontrolujte kábel/port“).
- Pri nezávažných nálezoch je lišta **žltá (UPOZORNENIE)**, nie červená;
  zdravie sa zníži maximálne na **94 % (Dobrý)**, aby nesvietilo „Výborný“.
- Overené na WDC WD5000AAKX v doku: 94 %, Dobrý, CRC 1 s vysvetlením
  a odporúčaním skontrolovať kábel/port.
- Dlhší popis sa zalomí podľa šírky okna; hlavička skráti dlhý model „…“,
  takže sa nerozšíri mimo okna.

## [2.24] - 2026-11-21

- **S.M.A.R.T. a sériové čísla pre dvojdiskový USB dok AXAGON ADSA-DC**:
  - dok vracia SCSI stav „CHECK CONDITION“ s fixed-format sense `70 00 01`
    (RECOVERED ERROR) — ten sa teraz správne vyhodnotí ako úspech
  - ATA príkaz sa adresuje na správny LUN (`PathId/TargetId/Lun`), takže
    druhý disk v doku sa už nečíta ako prvý
  - skutočný **model a sériové číslo** sa čítajú cez **ATA IDENTIFY DEVICE**
    (Windows pri doku hlásil pre oba disky „Generic Physical Disk“ a rovnaké SN)
  - identifikácia USB diskov prebieha paralelne s limitom, aby sa štart nezdržal
  - ATA čítanie má časový limit, takže zaspávajúci disk nezablokuje diagnostiku
- Overené na AXAGON ADSA-DC s dvoma diskami:
  - **TOSHIBA DT01ACA100**, S/N `27LDW30NS`, 17 SMART atribútov, 100 %, 33 °C, 7 039 h
  - **WDC WD5000AAKX-00ERMA0**, S/N `WD-WCC2EMS28839`, 17 SMART atribútov, 97 %, 34 °C, 2 056 h
- Sprievodca bezpečne aktualizuje kartu aj vtedy, keď sa výsledok vráti z iného
  vlákna (žiadne zaseknutie na „Zisťujem stav disku…“).

## [2.23] - 2026-11-15

- **S.M.A.R.T. v dvojdiskových USB doku/klonovacom systéme**:
  - pred ATA príkazom sa zisťuje skutočná SCSI adresa (`PathId / TargetId / Lun`)
    cez `IOCTL_SCSI_GET_ADDRESS`
  - tá sa nastaví do ATA PASS-THROUGH, takže druhý disk v doku sa už neadresuje
    ako prvý (predtým oba používali Lun 0 — rovnaké SN/model aj SMART)
  - do logu sa zapisuje adresa a dôvod zlyhania ATA čítania
- Ak mostík ATA príkazy vôbec nepodporuje, log teraz obsahuje presnú SCSI chybu,
  podľa ktorej sa dá doplniť špecifický protokol pre daný mostík.

## [2.22] - 2026-11-15

- **Inštalátor/aktualizácia už nekoliduje s bežiacou aplikáciou**:
  - pred kopírovaním súborov skontroluje, či `ZachranaDisku.exe` beží
  - ak áno, ponúkne: „Aplikácia práve beží. Ukončiť ju a pokračovať?“
  - po potvrdení ju najprv zavrie slušne (WM_CLOSE), potom v prípade potreby
    vynútene ukončí a čaká na ukončenie
  - ak ju zavrieť nemožno alebo používateľ odmietne, inštalácia sa **zruší**
  - pred samotným kopírovaním ešte raz overí, že aplikácia nebeží
  - tichá aktualizácia (`/AUTOUPDATE`) ukončí bežiacu aplikáciu automaticky
    (bez dialógu), takže in-app aktualizácia prebehne spoľahlivo

## [2.21] - 2026-11-15

- **S.M.A.R.T. pre disky za USB-SATA mostíkmi a v klonovacích/dokovacích systémoch**:
  - nové priame ATA čítanie cez SCSI ATA PASS-THROUGH (16 aj 12), ktoré obchádza
    WMI a funguje tam, kde Windows SMART neposkytne
  - načítajú sa atribúty ako v HD Tune: presunuté/nestabilné/neopraviteľné sektory,
    teplota, hodiny, cykly napájania, neočakávané vypnutia, životnosť SSD
  - každý disk sa čítá cez svoj `\\.\PhysicalDriveN`, takže v doku sa spracujú oba
- Oprava falošne zlého zdravia: životnosť sa už neodvodzuje z normalizovaných
  atribútov 173/177 (mohli ukázať napr. 32 % namiesto 100 %).
- Sériové číslo samé nuly (bežné pri USB mostíkoch) sa už nezobrazuje ako
  `0000000000000000`; použije sa disk číslo namiesto falošného S/N.
- Overené na WDC WDS250G2B0A v USB doku: 25 atribútov, životnosť 100 %,
  1 688 cyklov, 39 neočakávaných vypnutí, 0 vadných sektorov.

## [2.20] - 2026-11-15

- **Oprava dlhého čakania „Zisťujem stav partície...“ pri disku bez partície**:
  - pri celom disku bez súborového systému sa už nespúšťa rýchly test čítania
    (zbytočne zdržoval a pri prázdnom/USB disku mohol visieť)
  - S.M.A.R.T. má pri takomto disku limit **3 sekundy** namiesto 30; ak Windows
    neodpovie, karta ukáže „nedostupné“ a Sprievodca pokračuje
  - prázdny disk sa vyhodnotí za približne **2 sekundy**
- Do logu sa zapisuje čas S.M.A.R.T. kontroly a rýchleho testu čítania,
  aby sa prípadné spomalenie dalo ľahšie nájsť.

## [2.19] - 2026-11-15

- **Hlavný zoznam v Sprievodcovi zobrazuje všetky disky**, aj keď nemajú
  použiteľnú partíciu — nový, prázdny, RAW alebo offline disk.
  - taký disk sa zobrazí ako „Disk N · celý disk“ a dá sa vybrať
  - nepoužiteľné kroky sú **šedé** (napr. offline disk)
- **Sprievodca pre prázdny/RAW disk** už neponúka kopírovanie súborov ani opravu:
  - **Plná kontrola povrchu**
  - **Vytvoriť partíciu** — otvorí záložku Disk s vybraným diskom
    a predvyplnenou voľbou vytvoriť jednu partíciu
  - **Záchrana súborov** (hĺbková) pre prípad, že tam predtým boli dáta
- RAW partícia s tabuľkou partícií ponúka aj kontrolu povrchu.
- Offline disk upozorní „Disk je offline“ a všetky akcie sú nedostupné.
- Disk len na čítanie ponúkne kontrolu povrchu a záchranu, ale vytvorenie
  partície je zablokované.
- Rýchly test čítania sa preskakuje pre virtuálne disky (VHD), aby sa
  nezobrazovali nerealistické rýchlosti z pamäte.
- Tlačidlá v Sprievodcovi už nemajú pevné čísla 1/2/3 — menia sa podľa situácie.

## [2.18] - 2026-11-09

- **Oprava falošného „Windows 10/11: CHÝBA“** na niektorých PC s Windows 11:
  - build sa už nečíta cez `Environment.OSVersion`, ktorý pri zapnutom
    kompatibilnom režime hlási nepravdivé číslo (napr. 6002 = Vista SP2)
  - nový build sa čítá z registry `CurrentBuildNumber` a ako záloha cez
    `RtlGetVersion` (obchádza kompatibilné režimy)
  - kontrola zobrazí napr. „Windows 11 · build 22631 · 64-bit“
- Ak je Windows skutočne starší ako 10, kontrola ho stále správne odmietne.

## [2.17] - 2026-11-09

- **Rýchly test čítania pri diagnostike** (Sprievodca):
  - 12 vzoriek po 4 MB (48 MB) — hustejšie na začiatku disku, zvyšok rovnomerne
  - maximálne 6 sekúnd, takže štart sa nezdrží
  - meria priame čítanie bez cache, ak to radič podporuje
  - rýchlosť sa porovnáva podľa typu disku a zbernice (USB, SATA, NVMe, SSD/HDD)
- **Zdravie disku už neukazuje 100 %, keď je disk podozrivý**:
  - pomalé čítanie zníži zdravie a pridá „odporúčaná kontrola povrchu“
  - viac ako 15 000 hodín (625 dní) zníži zdravie a pridá „zvážte výmenu“
  - viac ako 30 000 hodín odporúča výmenu disku
  - chyba čítania alebo časový limit testu zníži zdravie výraznejšie
- Karta stavu zobrazuje **Čítanie** (MB/s) farebne podľa výsledku.
- Pri pomalom disku pribudne tlačidlo **Plná kontrola povrchu**, ktoré otvorí
  záložku Povrch s vybraným diskom.
- Overené na WDC WDS250G2B0A (USB SSD, 15 383 h, 640 dní):
  zdravie **80 % — Pozor**, čítanie **39,5 MB/s**, upozornenie na vek aj pomalé čítanie.
- „O programe“ doplnené o rýchly test čítania a hodnotenie veku disku.

## [2.16] - 2026-11-09

- **Lišta aktualizácie**: percento sťahovania (napr. `18 %`, `100 %`) sa už
  nezalamuje na dva riadky; stĺpec je širší a číslo je vždy na jednom riadku.
- **Kruhový ukazovateľ zdravia**: percento je presne vycentrované v kruhu.
- **O programe** obsahuje kompletný zoznam funkcií vrátane aktualizácií,
  rozsahu kontroly povrchu, mapy, štatistík a SMART/NVMe karty.
  Sekcia s nepoužitými nástrojmi je odstránená.
- **Stabilné rozloženie pri zmene veľkosti okna**:
  - hlavička má pevné dvojriadkové rozloženie (disk, tlačidlá, info, administrátor)
  - záložky Boot, Disk, Diagnóza, Oprava, Protokol a Záchrana súborov už
    nezalamujú tlačidlá na ďalší riadok
  - Oprava má dva pevné riadky tlačidiel, Záchrana súborov tri
  - dlhé varovné texty sa zalamujú podľa šírky okna namiesto odrezania
- Povrch, Záchrana súborov a nové karty si držia rovnaké pozície tlačidiel
  pri zväčšení aj zmenšení okna.

## [2.15] - 2026-11-09

- **Grafická karta stavu disku v Sprievodcovi** (vpravo od verdiktu, podobne ako
  CrystalDiskInfo):
  - kruhový ukazovateľ zdravia 0–100 % s hodnotením Výborný / Dobrý / Pozor / Kritický
  - teplota, zostávajúca životnosť SSD, hodiny a dni v prevádzke
  - presunuté, nestabilné a neopraviteľné sektory, chyby média a CRC
  - pri NVMe zápis/čítanie v TB a náhradné bloky
- **NVMe SMART/Health log page** cez Windows `DeviceIoControl`:
  - opotrebenie v % (rovnaké ako CrystalDiskInfo), náhradné bloky a ich prah,
    critical warning, media errors, unsafe shutdowns, dátové jednotky
  - overené na NVMe HFS001TEJ9X125N: 97 % zdravie, 3 % opotrebenie, 58 °C,
    9 039 h, zápis 49,4 TB, čítanie 96,8 TB
- **ATA/SATA SMART**: načítanie všetkých atribútov a presnejšie hodnotenie
  (5, 9, 12, 174, 187, 190/194, 197, 198, 199, 231/233, 241/242)
- Oprava priradenia SMART atribútov: atribúty sa už nepriradia inému disku,
  keď sa model nezhoduje.
- Karta zdravia zobrazuje aj dôvody alertu; pri čistom disku sa zbytočný
  textový S.M.A.R.T. riadok skryje.
- Health score sa počíta z opotrebenia, náhradných blokov, sektorov, médií,
  teploty a varovaní; pri vážnych chybách odporúča výmenu disku.

## [2.14] - 2026-11-09

- **Mapa povrchu ako HD Tune**:
  - jeden štvorec = väčší blok disku (pri 465 GB ≈ 236 MB), takže mapa má
    približne 2 000 prehľadných blokov namiesto 119 000 miniatúrnych bodov
  - žiadne čierne rámiky medzi blokmi, mapa vypĺňa celú plochu
  - svetlé pozadie podľa našej témy namiesto šedej mriežky
  - rovnaké farby v mape aj v legende
- **Rozsah kontroly Od bloku / Do bloku**:
  - kontrola sa dá spustiť od ľubovoľného bloku, napr. pokračovať po nedobehnutej kontrole
  - nová kontrola od bloku 0 mapu vymaže, pokračovanie od iného bloku ju doplní
  - po zrušení kontroly zostanú namerané bloky v mape
- **Výraznejšie štatistiky**: poškodené bloky v % a počte, rýchlosť, pozícia,
  uplynulý čas, ETA a veľkosť jedného štvorca mapy
- **Tlačidlo Opraviť** má pevné miesto vpravo a už neodskakuje naľavo
- Oprava vypnutého tlačidla má sivý vzhľad namiesto červenej.

## [2.13] - 2026-11-09

- **Aktualizácia nainštalovanej verzie**: inštalátor sa už nespúšťa počas behu programu.
  Program sa najprv zavrie, pomocný skript počká na jeho ukončenie a až potom spustí
  tichú inštaláciu. Odstraňuje chybu „Nepodarilo sa nainštalovať …ZachranaDisku.exe“.
- **Záchrana súborov**: prechod z načítavania súborov na opravu už nehlási falošné
  „práve prebieha operácia“. Načítavanie sa pri prechode na opravu bezpečne zruší;
  hláška zostáva len pri skutočnom kopírovaní.
- Záložka Záchrana súborov sa už nevyberá cez pevný index, ale cez svoju skutočnú
  záložku (po pridaní záložiek Disk a Povrch sa indexy posunuli).
- Diagnostika **dirty** NTFS už netvrdí, že Windows disk blokuje. Nové znenie:
  „NTFS je čitateľné, ale volume je označený ako dirty“ s vysvetlením, že obsah je
  čitateľný a najprv treba skopírovať súbory a potom spustiť chkdsk.
- Overené na disku D: (WDC WD5000LPVX, 465,75 GB NTFS, dirty bit).

## [2.12] - 2026-11-09

- Zarovnané pole **Systém súborov** a **Písmeno** v záložke Disk.
- Lišta aktualizácie má pevnú výšku riadku; po načítaní disku sa už neskryje.
- Nová záložka **Povrch**:
  - čítanie celého disku po 4 MB blokoch
  - vizuálna mapa OK / pomalé / chybné bloky
  - počet vadných sektorov, rýchlosť, ETA a možnosť zrušiť
  - CSV report
- Oprava vadných sektorov:
  - opakované čítanie a záloha čitateľných dát
  - zápis späť alebo nuly na vynútenie preradenia
  - overenie po zápise
- Testované na 512 MB a 2 GB VHDX; scan, mapa, report a oprava sektora prešli.

## [2.11] - 2026-11-09

- Nová záložka **Disk** na vymazanie celého disku.
- Rýchle vymazanie odstráni partície; dáta môžu byť ešte obnoviteľné.
- Úplné prepísanie nulami prepíše celý disk a overí začiatok/koniec.
- Po vyčistení vie vytvoriť jednu partíciu NTFS/FAT32, GPT/MBR, s písmenom
  a názvom.
- Aktuálny systémový disk a disk, z ktorého program beží, sú zablokované.
- Operácia vyžaduje potvrdenie textom a zaškrtnutie súhlasu.
- Pri úplnom prepise je viditeľný priebeh a možnosť zrušiť.
- Testované: rýchle vymazanie, FAT32 aj NTFS, GPT aj MBR, úplné nulovanie
  a opätovné vytvorenie partície.

## [2.10] - 2026-11-09

- Opravené zmiznutie tlačidla **Aktualizovať** a **X** po načítaní disku.
- Hlavička s dlhým popisom disku už nerozširuje celé okno do šírky.
- Lišta aktualizácie zostáva po načítaní disku plne viditeľná a klikateľná.
- Dopočítaná minimálna výška lišty, aby bolo X celé.

## [2.9] - 2026-11-09

- Opravené spustenie programu po dokončení inštalácie.
- Inštalátor teraz spúšťa `ZachranaDisku.exe` cez `ShellExecute`, takže
  aplikácia sa správne spustí s administrátorskými právami.
- Opravená chyba `CreateProcess zlyhala; kód 740` na poslednej obrazovke
  inštalátora.

## [2.8] - 2026-11-09

- Oznam o novej verzii má vyšší riadok a plne viditeľné tlačidlo X.
- Tlačidlo **Aktualizovať** priamo stiahne novú verziu s overením SHA256.
- **Inštalovaná verzia:** stiahne sa inštalátor, program sa zavrie, tiho sa nainštaluje a spustí sa nová verzia.
- **Prenosná verzia:** stiahne sa nový EXE, po zavretí programu sa prepíše pôvodný súbor a spustí sa nová verzia.
- Pri sťahovaní je v lište viditeľný priebeh v percentách.
- Inštalátor podporuje tichú auto-aktualizáciu cez `/AUTOUPDATE`.

## [2.7] - 2026-11-09

- Opravené rozpoznávanie MBR boot code: disk signature sa už nepovažuje za boot kód.
- Opravené vytvorenie `{ramdiskoptions}` pri pridávaní Windows RE / OEM recovery.
- Testované na klonovanom disku:
  - odstránený `bootmgr` a BCD → BIOS oprava ich obnovila
  - vynulovaný MBR boot code → `bootsect` ho obnovil
  - odstránené UEFI `bootmgfw.efi` a BCD → UEFI oprava ich obnovila
  - MBR → GPT konverzia cez `mbr2gpt` prešla
  - OEM recovery záznam sa pridal do BCD
- Oprava aktuálneho systémového disku je naďalej zablokovaná.

## [2.6] - 2026-11-09

- Nová záložka **Boot** na kontrolu a opravu bootovania Windows.
- Detekcia UEFI/BIOS, GPT/MBR, ESP, active partície, BCD a recovery.
- Oprava UEFI cez `bcdboot /f UEFI` a BIOS cez `bcdboot /f BIOS` + `bootsect`.
- Záloha BCD, boot súborov, MBR a VBR pred každou opravou.
- Oprava je povolená len pre iné disky; aktuálny systémový disk je blokovaný.
- Voliteľná konverzia MBR → GPT cez `mbr2gpt` s varovaním na BIOS a radiče.
- Pridanie Windows RE a OEM recovery (WIM) do boot menu.
- Popis nastavení BIOS/UEFI a upozornenie na SATA/RAID/AHCI radiče.

## [2.5] - 2026-11-09

- Prenosný súbor premenovaný na `ZachranaDisku.exe`; názov aplikácie zostáva „Zdenko, zachráň ma!“.
- Inštalátor má názov `ZachranaDisku-Setup-2.5.exe`.
- Pridaná kontrola novšej verzie pri spustení aplikácie.
- Nová stránka na stiahnutie na GitHub Pages.
- Prenosná verzia a inštalátor sa vydávajú cez GitHub Releases.
- `latest.json` obsahuje verziu, odkazy, veľkosť a SHA256.
- Doplnené vydávanie cez `release.ps1`.

## [2.4] - 2026-11-06

- Kontrola prostredia pri prvom spustení je tichá; ak je všetko v poriadku, okno sa nezobrazí.
- Chýbajúce súčasti sa automaticky doinštalujú a info okno sa samo zavrie.
- V Diagnóze pribudla kontrola systémových súborov Windows cez DISM CheckHealth.
- Pri zistení poškodenia ponúkne opravu cez DISM RestoreHealth + SFC /scannow.

## [2.3] - 2026-11-06

- Inštalátor ponúka inštaláciu alebo spustenie bez inštalácie (prenosná verzia).
- Prenosná verzia zostáva jeden self-contained súbor.

## [2.2] - 2026-11-05

- Nová moderná ikona disku s háčikom.
- Farebná gradientová hlavička namiesto čiernej.
- Automatické rozpoznávanie všetkých S.M.A.R.T. problémov naraz.
- S.M.A.R.T. zobrazuje dni v prevádzke aj pri alerte.

## [2.1] - 2026-11-05

- Názov „Zdenko, zachráň ma!“.
- S.M.A.R.T. v Sprievodcovi: dni v prevádzke, všetky alerty, odporúčanie výmeny disku.
- Obnovenie prístupu je súčasťou Opravy, bez samostatného tlačidla.
- Stromová záchrana súborov a jedno tlačidlo „Zachrániť“.

## [2.0] - 2026-11-04

- Prvé vydanie: NTFS/FAT32 diagnostika, oprava, záchrana súborov, obrazy diskov a S.M.A.R.T.
