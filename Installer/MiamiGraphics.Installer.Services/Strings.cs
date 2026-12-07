using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MiamiGraphics.Installer.Services;

public static class Strings
{
	private static class Dict
	{
		private static readonly (string Key, string Ru, string En, string Pl, string De, string Uk)[] Table = new (string, string, string, string, string, string)[97]
		{
			("main.caption", "УСТАНОВКА", "SETUP", "INSTALACJA", "INSTALLATION", "ВСТАНОВЛЕННЯ"),
			("main.intro", "Редуксы, ганпаки, миникарты и звуки для GTA V в одном лаунчере. Выбери папку и нажми «Установить».", "Reduxes, gunpacks, minimaps and sounds for GTA V in one launcher. Pick a folder and click “Install”.", "Reduxy, gunpacki, minimapy i dźwięki do GTA V w jednym launcherze. Wybierz folder i kliknij „Zainstaluj”.", "Reduxes, Gunpacks, Minimaps und Sounds für GTA V in einem Launcher. Wähle einen Ordner und klick auf „Installieren“.", "Редукси, ганпаки, мінікарти та звуки для GTA V в одному лаунчері. Обери папку й натисни «Встановити»."),
			("main.sourceCaption", "ОТКУДА КАЧАТЬ", "DOWNLOAD FROM", "SKĄD POBIERAĆ", "DOWNLOAD-QUELLE", "ЗВІДКИ ЗАВАНТАЖУВАТИ"),
			("main.sourceEu", "Напрямую", "Direct", "Bezpośrednio", "Direkt", "Напряму"),
			("main.sourceRu", "Наш сервер", "Our server", "Nasz serwer", "Unser Server", "Наш сервер"),
			("main.install", "Установить", "Install", "Zainstaluj", "Installieren", "Встановити"),
			("main.folderCaption", "ПАПКА УСТАНОВКИ", "INSTALL LOCATION", "FOLDER INSTALACJI", "INSTALLATIONSORDNER", "ПАПКА ВСТАНОВЛЕННЯ"),
			("main.change", "Изменить", "Change", "Zmień", "Ändern", "Змінити"),
			("main.space", "Займёт ~{need} · свободно {free}", "Needs ~{need} · {free} free", "Zajmie ~{need} · wolne {free}", "Braucht ~{need} · {free} frei", "Займе ~{need} · вільно {free}"),
			("main.spaceNeed", "Займёт ~{need}", "Needs ~{need}", "Zajmie ~{need}", "Braucht ~{need}", "Займе ~{need}"),
			("unit.mb", "{n} МБ", "{n} MB", "{n} MB", "{n} MB", "{n} МБ"),
			("unit.gb", "{n} ГБ", "{n} GB", "{n} GB", "{n} GB", "{n} ГБ"),
			("brand.quote1", "Редуксы, ганпаки, миникарты и звуки для GTA V - в одном лаунчере.", "Reduxes, gunpacks, minimaps and sounds for GTA V - in one launcher.", "Reduxy, gunpacki, minimapy i dźwięki do GTA V - w jednym launcherze.", "Reduxe, Gunpacks, Minimaps und Sounds für GTA V - in einem Launcher.", "Редукси, ганпаки, мінікарти та звуки для GTA V - в одному лаунчері."),
			("brand.quote2", "Любой мод снимается в один клик, игра возвращается к чистым файлам.", "Any mod comes off in one click, and the game goes back to clean files.", "Każdy mod usuniesz jednym kliknięciem, a gra wróci do czystych plików.", "Jeder Mod lässt sich mit einem Klick entfernen, und das Spiel ist wieder auf sauberen Dateien.", "Будь-який мод знімається в один клік, і гра повертається до чистих файлів."),
			("brand.quote3", "При первом запуске лаунчер готовит чистый update.rpf - оригинал всегда можно вернуть.", "On first launch the launcher prepares a clean update.rpf - the original can always be restored.", "Przy pierwszym uruchomieniu launcher przygotowuje czysty update.rpf - oryginał zawsze można przywrócić.", "Beim ersten Start bereitet der Launcher eine saubere update.rpf vor - das Original lässt sich jederzeit zurückholen.", "Під час першого запуску лаунчер готує чистий update.rpf - оригінал завжди можна повернути."),
			("brand.quote4", "Свой редукс собирается из частей: небо, миникарта, прицел, звуки и маппинг.", "Build your own redux from parts: sky, minimap, crosshair, sounds and mapping.", "Własny redux złożysz z części: niebo, minimapa, celownik, dźwięki i mapping.", "Bau dir deinen eigenen Redux aus Bausteinen: Himmel, Minimap, Fadenkreuz, Sounds und Mapping.", "Власний редукс збирається з частин: небо, мінікарта, приціл, звуки та мапінг."),
			("brand.quote5", "Новые редуксы, ганпаки и бронежилеты появляются в каталоге без обновления лаунчера.", "New reduxes, gunpacks and armor vests show up in the catalog without a launcher update.", "Nowe reduxy, gunpacki i kamizelki pojawiają się w katalogu bez aktualizacji launchera.", "Neue Reduxe, Gunpacks und Schutzwesten erscheinen im Katalog ohne Launcher-Update.", "Нові редукси, ганпаки та бронежилети з’являються в каталозі без оновлення лаунчера."),
			("done.caption", "УСТАНОВКА ЗАВЕРШЕНА", "SETUP COMPLETE", "INSTALACJA ZAKOŃCZONA", "INSTALLATION ABGESCHLOSSEN", "ВСТАНОВЛЕННЯ ЗАВЕРШЕНО"),
			("done.title", "Всё готово", "All set", "Wszystko gotowe", "Alles bereit", "Усе готово"),
			("done.text", "Miami Graphics установлен. Запускай - редуксы, ганпаки и миникарты уже ждут в каталоге.", "Miami Graphics is installed. Launch it - reduxes, gunpacks and minimaps are waiting in the catalog.", "Miami Graphics jest zainstalowany. Uruchom - reduxy, gunpacki i minimapy czekają w katalogu.", "Miami Graphics ist installiert. Starte ihn - Reduxes, Gunpacks und Minimaps warten im Katalog.", "Miami Graphics встановлено. Запускай - редукси, ганпаки й мінікарти вже чекають у каталозі."),
			("done.launch", "Запустить Miami Graphics", "Launch Miami Graphics", "Uruchom Miami Graphics", "Miami Graphics starten", "Запустити Miami Graphics"),
			("done.openFolder", "Открыть", "Open", "Otwórz", "Öffnen", "Відкрити"),
			("done.size", "Занято {size}", "Uses {size}", "Zajmuje {size}", "Belegt {size}", "Займає {size}"),
			("done.shortcutsCaption", "ЯРЛЫКИ", "SHORTCUTS", "SKRÓTY", "VERKNÜPFUNGEN", "ЯРЛИКИ"),
			("done.shortcutsBoth", "Рабочий стол и меню «Пуск»", "Desktop and Start menu", "Pulpit i menu Start", "Desktop und Startmenü", "Робочий стіл і меню «Пуск»"),
			("done.shortcutsDesktop", "Рабочий стол", "Desktop", "Pulpit", "Desktop", "Робочий стіл"),
			("done.shortcutsStart", "Меню «Пуск»", "Start menu", "Menu Start", "Startmenü", "Меню «Пуск»"),
			("uninstall.caption", "УДАЛЕНИЕ", "UNINSTALL", "DEINSTALACJA", "DEINSTALLATION", "ВИДАЛЕННЯ"),
			("uninstall.title", "Удалить Miami Graphics?", "Uninstall Miami Graphics?", "Odinstalować Miami Graphics?", "Miami Graphics deinstallieren?", "Видалити Miami Graphics?"),
			("uninstall.text", "Ярлыки и папка приложения будут удалены. Настройки и статистика останутся - если не отметишь ниже.", "Shortcuts and the app folder will be removed. Settings and stats stay - unless you tick the box below.", "Skróty i folder aplikacji zostaną usunięte. Ustawienia i statystyki pozostaną - chyba że zaznaczysz to poniżej.", "Verknüpfungen und der Programmordner werden gelöscht. Einstellungen und Statistik bleiben - außer du setzt unten den Haken.", "Ярлики та папку застосунку буде видалено. Налаштування й статистика залишаться - якщо не позначиш нижче."),
			("uninstall.wipeUserData", "Удалить и пользовательские данные", "Also delete user data", "Usuń także dane użytkownika", "Auch Benutzerdaten löschen", "Видалити також дані користувача"),
			("uninstall.confirm", "Удалить", "Uninstall", "Odinstaluj", "Deinstallieren", "Видалити"),
			("uninstall.cancel", "Отмена", "Cancel", "Anuluj", "Abbrechen", "Скасувати"),
			("uninstalled.caption", "ГОТОВО", "DONE", "GOTOWE", "FERTIG", "ГОТОВО"),
			("uninstalled.title", "Удалено", "Removed", "Usunięto", "Entfernt", "Видалено"),
			("uninstalled.text", "Miami Graphics удалён с вашего устройства.", "Miami Graphics has been removed from your device.", "Miami Graphics został usunięty z Twojego urządzenia.", "Miami Graphics wurde von deinem Gerät entfernt.", "Miami Graphics видалено з вашого пристрою."),
			("uninstalled.close", "Закрыть", "Close", "Zamknij", "Schließen", "Закрити"),
			("error.caption", "ОШИБКА", "ERROR", "BŁĄD", "FEHLER", "ПОМИЛКА"),
			("error.title", "Не удалось установить", "Installation failed", "Nie udało się zainstalować", "Installation fehlgeschlagen", "Не вдалося встановити"),
			("error.text", "Проверь подключение к интернету и попробуй ещё раз.", "Check your internet connection and try again.", "Sprawdź połączenie z internetem i spróbuj ponownie.", "Prüf deine Internetverbindung und versuch es noch mal.", "Перевір підключення до інтернету й спробуй ще раз."),
			("error.retry", "Повторить", "Retry", "Spróbuj ponownie", "Erneut versuchen", "Повторити"),
			("error.openLog", "Показать журнал", "Show log", "Pokaż dziennik", "Log anzeigen", "Показати журнал"),
			("folder.title", "Выберите папку для установки Miami Graphics", "Choose a folder to install Miami Graphics", "Wybierz folder instalacji Miami Graphics", "Wähle den Installationsordner für Miami Graphics", "Оберіть папку для встановлення Miami Graphics"),
			("silentFail.caption", "Miami Graphics - обновление", "Miami Graphics - update", "Miami Graphics - aktualizacja", "Miami Graphics - Update", "Miami Graphics - оновлення"),
			("silentFail.text", "Обновление не установилось: {error}\n\nЛаунчер остался на прежней версии. Попробуйте обновиться ещё раз или скачайте установщик с сайта.", "The update wasn't installed: {error}\n\nThe launcher stays on the previous version. Try updating again or download the installer from the website.", "Aktualizacja się nie zainstalowała: {error}\n\nLauncher pozostał w poprzedniej wersji. Spróbuj zaktualizować go jeszcze raz albo pobierz instalator ze strony.", "Das Update wurde nicht installiert: {error}\n\nDer Launcher bleibt auf der bisherigen Version. Versuch das Update noch mal oder lade den Installer von der Website herunter.", "Оновлення не встановилося: {error}\n\nЛаунчер залишився на попередній версії. Спробуйте оновитися ще раз або завантажте інсталятор із сайту."),
			("rollback.text", "Обновление не удалось, вернули прежнюю версию.\n\nВерсия {version} не запустилась, сейчас снова {previous}. Сам лаунчер эту версию больше ставить не будет.", "The update failed, we restored the previous version.\n\nVersion {version} didn't start, you're back on {previous}. The launcher won't install this version automatically again.", "Aktualizacja nie powiodła się, przywróciliśmy poprzednią wersję.\n\nWersja {version} się nie uruchomiła, znowu działa {previous}. Launcher nie zainstaluje już tej wersji automatycznie.", "Das Update ist fehlgeschlagen, die vorherige Version wurde wiederhergestellt.\n\nVersion {version} ist nicht gestartet, jetzt läuft wieder {previous}. Der Launcher installiert diese Version nicht mehr automatisch.", "Оновлення не вдалося, повернули попередню версію.\n\nВерсія {version} не запустилася, зараз знову {previous}. Сам лаунчер цю версію більше не ставитиме."),
			("fatal.text", "Установщик Miami Graphics не смог запуститься:\n{error}\n\nПодробности записаны в журнал:\n{log}\n\nПришли этот файл в тикет на нашем Discord-сервере - разберёмся.", "The Miami Graphics installer couldn't start:\n{error}\n\nDetails were written to the log:\n{log}\n\nSend this file in a ticket on our Discord server - we'll sort it out.", "Instalator Miami Graphics nie mógł się uruchomić:\n{error}\n\nSzczegóły zapisano w dzienniku:\n{log}\n\nWyślij ten plik w zgłoszeniu na naszym serwerze Discord - zajmiemy się tym.", "Der Miami Graphics Installer konnte nicht starten:\n{error}\n\nDetails stehen im Log:\n{log}\n\nSchick diese Datei in einem Ticket auf unserem Discord-Server - wir kümmern uns darum.", "Інсталятор Miami Graphics не зміг запуститися:\n{error}\n\nПодробиці записано в журнал:\n{log}\n\nНадішли цей файл у тікет на нашому Discord-сервері - розберемося."),
			("step.prep", "Подготовка", "Preparing", "Przygotowanie", "Vorbereitung", "Підготовка"),
			("step.download", "Загрузка", "Downloading", "Pobieranie", "Download", "Завантаження"),
			("step.extract", "Распаковка", "Extracting", "Rozpakowywanie", "Entpacken", "Розпакування"),
			("step.final", "Финальный штрих", "Finishing up", "Ostatnie szlify", "Letzter Schliff", "Фінальний штрих"),
			("step.bridgeDownload", "Загрузка установщика", "Downloading the installer", "Pobieranie instalatora", "Download des Installers", "Завантаження інсталятора"),
			("step.bridgeHandoff", "Запуск установки", "Starting the installation", "Uruchamianie instalacji", "Start der Installation", "Запуск встановлення"),
			("step.stop", "Остановка", "Stopping", "Zatrzymywanie", "Beenden", "Зупинка"),
			("step.remove", "Удаление", "Removing", "Usuwanie", "Entfernen", "Видалення"),
			("status.closingLauncher", "Закрываю запущенный лаунчер…", "Closing the running launcher…", "Zamykam uruchomiony launcher…", "Laufender Launcher wird geschlossen…", "Закриваю запущений лаунчер…"),
			("status.pickingServer", "Выбираю быстрый сервер…", "Picking a fast server…", "Wybieram szybki serwer…", "Schneller Server wird gesucht…", "Обираю швидкий сервер…"),
			("status.retryPass", "Сервера не ответили, пробую ещё раз ({pass}/{passes})…", "Servers didn't respond, trying again ({pass}/{passes})…", "Serwery nie odpowiedziały, próbuję ponownie ({pass}/{passes})…", "Server antworten nicht, neuer Versuch ({pass}/{passes})…", "Сервери не відповіли, пробую ще раз ({pass}/{passes})…"),
			("status.fallbackServer", "Основной сервер недоступен, переключаюсь на резервный…", "Main server unavailable, switching to a backup…", "Główny serwer niedostępny, przełączam na zapasowy…", "Hauptserver nicht erreichbar, Wechsel zum Ersatzserver…", "Основний сервер недоступний, перемикаюся на резервний…"),
			("status.slowServer", "Сервер отдаёт медленно, пробую другой…", "The server is slow, trying another one…", "Serwer działa wolno, próbuję innego…", "Server ist langsam, versuche einen anderen…", "Сервер віддає повільно, пробую інший…"),
			("status.connecting", "Подключаюсь к серверу…", "Connecting to the server…", "Łączę z serwerem…", "Verbindung zum Server wird hergestellt…", "Підключаюся до сервера…"),
			("status.verifyingArchive", "Проверяю целостность архива…", "Checking archive integrity…", "Sprawdzam integralność archiwum…", "Integrität des Archivs wird geprüft…", "Перевіряю цілісність архіву…"),
			("status.swappingFiles", "Подменяю файлы…", "Replacing files…", "Podmieniam pliki…", "Dateien werden ersetzt…", "Замінюю файли…"),
			("status.removingOld", "Удаляю старую установку…", "Removing the old installation…", "Usuwam starą instalację…", "Alte Installation wird entfernt…", "Видаляю стару інсталяцію…"),
			("status.verifyingSetup", "Проверяю целостность установщика…", "Checking installer integrity…", "Sprawdzam integralność instalatora…", "Integrität des Installers wird geprüft…", "Перевіряю цілісність інсталятора…"),
			("status.startingSetup", "Запускаю установщик Miami Graphics…", "Starting the Miami Graphics installer…", "Uruchamiam instalator Miami Graphics…", "Miami Graphics Installer wird gestartet…", "Запускаю інсталятор Miami Graphics…"),
			("status.closingApp", "Закрываю Miami Graphics", "Closing Miami Graphics", "Zamykam Miami Graphics", "Miami Graphics wird geschlossen", "Закриваю Miami Graphics"),
			("status.removingFiles", "Удаление файлов", "Removing files", "Usuwanie plików", "Dateien werden entfernt", "Видалення файлів"),
			("status.removingUserData", "Удаление пользовательских данных", "Removing user data", "Usuwanie danych użytkownika", "Benutzerdaten werden entfernt", "Видалення даних користувача"),
			("status.cleaningUp", "Чистка ярлыков и реестра", "Cleaning up shortcuts and registry", "Czyszczenie skrótów i rejestru", "Verknüpfungen und Registry werden bereinigt", "Очищення ярликів і реєстру"),
			("zapret.checking", "Проверяю Zapret…", "Checking Zapret…", "Sprawdzam Zapret…", "Zapret wird geprüft…", "Перевіряю Zapret…"),
			("zapret.installingTo", "Устанавливаю Zapret в {dir}…", "Installing Zapret to {dir}…", "Instaluję Zapret w {dir}…", "Zapret wird in {dir} installiert…", "Встановлюю Zapret у {dir}…"),
			("zapret.downloading", "Скачиваю Zapret…", "Downloading Zapret…", "Pobieram Zapret…", "Zapret wird heruntergeladen…", "Завантажую Zapret…"),
			("zapret.downloadingPct", "Скачиваю Zapret… {pct}%  ·  {speed} MB/s", "Downloading Zapret… {pct}%  ·  {speed} MB/s", "Pobieram Zapret… {pct}%  ·  {speed} MB/s", "Zapret wird heruntergeladen… {pct}%  ·  {speed} MB/s", "Завантажую Zapret… {pct}%  ·  {speed} MB/s"),
			("zapret.downloadingKb", "Скачиваю Zapret… {kb} KB  ·  {speed} MB/s", "Downloading Zapret… {kb} KB  ·  {speed} MB/s", "Pobieram Zapret… {kb} KB  ·  {speed} MB/s", "Zapret wird heruntergeladen… {kb} KB  ·  {speed} MB/s", "Завантажую Zapret… {kb} KB  ·  {speed} MB/s"),
			("zapret.extracting", "Распаковываю Zapret…", "Extracting Zapret…", "Rozpakowuję Zapret…", "Zapret wird entpackt…", "Розпаковую Zapret…"),
			("zapret.starting", "Запускаю Zapret…", "Starting Zapret…", "Uruchamiam Zapret…", "Zapret wird gestartet…", "Запускаю Zapret…"),
			("zapret.downloadingUpdate", "Скачиваю новую версию Zapret…", "Downloading the new Zapret version…", "Pobieram nową wersję Zapret…", "Neue Zapret-Version wird heruntergeladen…", "Завантажую нову версію Zapret…"),
			("zapret.updatingInPlace", "Обновляю Zapret в вашей папке…", "Updating Zapret in your folder…", "Aktualizuję Zapret w Twoim folderze…", "Zapret wird in deinem Ordner aktualisiert…", "Оновлюю Zapret у вашій папці…"),
			("zapret.restoringLists", "Возвращаю ваши домены и адреса…", "Restoring your domains and addresses…", "Przywracam Twoje domeny i adresy…", "Deine Domains und Adressen werden wiederhergestellt…", "Повертаю ваші домени й адреси…"),
			("zapret.restarting", "Перезапускаю Zapret… (до 30 сек)", "Restarting Zapret… (up to 30 s)", "Uruchamiam ponownie Zapret… (do 30 s)", "Zapret wird neu gestartet… (bis zu 30 s)", "Перезапускаю Zapret… (до 30 с)"),
			("zapret.brokenArchive", "Битый архив Zapret - резервный сервер…", "Broken Zapret archive - trying a backup server…", "Uszkodzone archiwum Zapret - serwer zapasowy…", "Zapret-Archiv beschädigt - Ersatzserver…", "Пошкоджений архів Zapret - резервний сервер…"),
			("zapret.fallbackServer", "Переключаюсь на резервный сервер Zapret…", "Switching to a backup Zapret server…", "Przełączam na zapasowy serwer Zapret…", "Wechsel zum Zapret-Ersatzserver…", "Перемикаюся на резервний сервер Zapret…"),
			("err.noTrustedMirrors", "Не осталось ни одного доверенного адреса загрузки. Установка отменена.", "No trusted download address is left. Installation cancelled.", "Nie został żaden zaufany adres pobierania. Instalacja anulowana.", "Es ist keine vertrauenswürdige Download-Adresse übrig. Installation abgebrochen.", "Не залишилося жодної довіреної адреси завантаження. Встановлення скасовано."),
			("err.payloadTampered", "Скачанный установочный архив не прошёл проверку подлинности и был удалён. Установка отменена. Это бывает при подмене файла в сети (публичный Wi-Fi, «ускорители» и антивирусы с перехватом трафика) - попробуйте другую сеть или скачайте установщик заново с сайта.", "The downloaded setup archive failed the authenticity check and was deleted. Installation cancelled. This happens when the file is swapped on the way (public Wi-Fi, “boosters”, antivirus that intercepts traffic) - try another network or download the installer again from the website.", "Pobrane archiwum instalacyjne nie przeszło weryfikacji autentyczności i zostało usunięte. Instalacja anulowana. Tak bywa, gdy plik zostanie podmieniony w sieci (publiczne Wi-Fi, „przyspieszacze”, antywirusy przechwytujące ruch) - spróbuj innej sieci albo pobierz instalator ponownie ze strony.", "Das heruntergeladene Archiv hat die Echtheitsprüfung nicht bestanden und wurde gelöscht. Installation abgebrochen. Das passiert, wenn die Datei unterwegs ausgetauscht wird (öffentliches WLAN, „Booster“, Virenscanner mit Traffic-Prüfung) - versuch ein anderes Netz oder lade den Installer neu von der Website.", "Завантажений інсталяційний архів не пройшов перевірку автентичності й був видалений. Встановлення скасовано. Так буває, коли файл підміняють у мережі (публічний Wi-Fi, «прискорювачі», антивіруси з перехопленням трафіку) - спробуйте іншу мережу або завантажте інсталятор заново із сайту."),
			("err.downloadFailed", "Не удалось скачать установочные файлы ни с одного сервера. Проверьте интернет-соединение и попробуйте снова.", "Couldn't download the setup files from any server. Check your internet connection and try again.", "Nie udało się pobrać plików instalacyjnych z żadnego serwera. Sprawdź połączenie z internetem i spróbuj ponownie.", "Die Installationsdateien konnten von keinem Server geladen werden. Prüf deine Internetverbindung und versuch es noch mal.", "Не вдалося завантажити інсталяційні файли з жодного сервера. Перевірте інтернет-з’єднання та спробуйте знову."),
			("err.payloadTamperedBeforeExtract", "Установочный архив не прошёл проверку подлинности перед распаковкой и был удалён. Установка отменена - ничего не записано. Запустите установщик ещё раз.", "The setup archive failed the authenticity check before extraction and was deleted. Installation cancelled - nothing was written. Run the installer again.", "Archiwum instalacyjne nie przeszło weryfikacji autentyczności przed rozpakowaniem i zostało usunięte. Instalacja anulowana - nic nie zapisano. Uruchom instalator jeszcze raz.", "Das Installationsarchiv hat vor dem Entpacken die Echtheitsprüfung nicht bestanden und wurde gelöscht. Installation abgebrochen - es wurde nichts geschrieben. Starte den Installer noch mal.", "Інсталяційний архів не пройшов перевірку автентичності перед розпакуванням і був видалений. Встановлення скасовано - нічого не записано. Запустіть інсталятор ще раз."),
			("err.archiveEntryOutside", "Запись архива выходит за пределы каталога распаковки: {entry}", "An archive entry points outside the extraction folder: {entry}", "Wpis archiwum wychodzi poza folder rozpakowywania: {entry}", "Ein Archiveintrag zeigt aus dem Entpackordner heraus: {entry}", "Запис архіву виходить за межі папки розпакування: {entry}"),
			("err.filesLocked", "Не удалось записать файлы установки (их держит другой процесс): {files}. Закройте лаунчер и антивирус и запустите установщик ещё раз.", "Couldn't write the setup files (another process is holding them): {files}. Close the launcher and your antivirus and run the installer again.", "Nie udało się zapisać plików instalacji (trzyma je inny proces): {files}. Zamknij launcher i antywirus, a potem uruchom instalator jeszcze raz.", "Die Installationsdateien konnten nicht geschrieben werden (ein anderer Prozess hält sie fest): {files}. Schließ den Launcher und den Virenscanner und starte den Installer noch mal.", "Не вдалося записати файли встановлення (їх тримає інший процес): {files}. Закрийте лаунчер і антивірус та запустіть інсталятор ще раз."),
			("err.andMore", "и ещё {count}", "and {count} more", "i jeszcze {count}", "und {count} weitere", "і ще {count}"),
			("err.incomplete", "Установка неполная - не хватает: {files}. Запустите установщик ещё раз.", "The installation is incomplete - missing: {files}. Run the installer again.", "Instalacja jest niekompletna - brakuje: {files}. Uruchom instalator jeszcze raz.", "Die Installation ist unvollständig - es fehlt: {files}. Starte den Installer noch mal.", "Встановлення неповне - бракує: {files}. Запустіть інсталятор ще раз."),
			("err.versionUnreadable", "Не удалось прочитать версию установленного лаунчера: {error}", "Couldn't read the version of the installed launcher: {error}", "Nie udało się odczytać wersji zainstalowanego launchera: {error}", "Die Version des installierten Launchers konnte nicht gelesen werden: {error}", "Не вдалося прочитати версію встановленого лаунчера: {error}"),
			("err.wrongVersion", "Установлена не та версия лаунчера: на диске {got}, установщик нёс {want}. Скачайте установщик заново с сайта.", "The wrong launcher version was installed: {got} on disk, but the installer carried {want}. Download the installer again from the website.", "Zainstalowano niewłaściwą wersję launchera: na dysku jest {got}, a instalator zawierał {want}. Pobierz instalator ponownie ze strony.", "Falsche Launcher-Version installiert: auf dem Datenträger liegt {got}, der Installer enthielt {want}. Lade den Installer noch mal von der Website herunter.", "Встановлено не ту версію лаунчера: на диску {got}, а інсталятор містив {want}. Завантажте інсталятор заново із сайту."),
			("err.bridgeNoHash", "Режим bridging включён, но в сборку не вшит эталон установщика (SHA-256). Установка отменена.", "Bridging mode is on, but this build has no reference hash (SHA-256) for the installer. Installation cancelled.", "Tryb bridging jest włączony, ale ta wersja instalatora nie ma wzorcowego skrótu (SHA-256). Instalacja anulowana.", "Der Bridging-Modus ist aktiv, aber in diesem Build fehlt der Referenz-Hash (SHA-256) des Installers. Installation abgebrochen.", "Режим bridging увімкнено, але в збірку не вшито еталон інсталятора (SHA-256). Встановлення скасовано."),
			("err.bridgeUntrustedUrl", "Адрес установщика не входит в список доверенных. Установка отменена.", "The installer address is not on the trusted list. Installation cancelled.", "Adres instalatora nie jest na liście zaufanych. Instalacja anulowana.", "Die Adresse des Installers steht nicht auf der Vertrauensliste. Installation abgebrochen.", "Адреса інсталятора не входить до списку довірених. Встановлення скасовано."),
			("err.bridgeSetupTampered", "Скачанный установщик не прошёл проверку подлинности и был удалён. Установка отменена.", "The downloaded installer failed the authenticity check and was deleted. Installation cancelled.", "Pobrany instalator nie przeszedł weryfikacji autentyczności i został usunięty. Instalacja anulowana.", "Der heruntergeladene Installer hat die Echtheitsprüfung nicht bestanden und wurde gelöscht. Installation abgebrochen.", "Завантажений інсталятор не пройшов перевірку автентичності й був видалений. Встановлення скасовано."),
			("err.bridgeStubMissing", "Velopack stub не был скачан.", "The Velopack stub was not downloaded.", "Nie pobrano stuba Velopack.", "Der Velopack-Stub wurde nicht heruntergeladen.", "Velopack stub не було завантажено.")
		};

		public static readonly Dictionary<string, string> Ru = Build(((string Key, string Ru, string En, string Pl, string De, string Uk) r) => r.Ru);

		public static readonly Dictionary<string, string> En = Build(((string Key, string Ru, string En, string Pl, string De, string Uk) r) => r.En);

		public static readonly Dictionary<string, string> Pl = Build(((string Key, string Ru, string En, string Pl, string De, string Uk) r) => r.Pl);

		public static readonly Dictionary<string, string> De = Build(((string Key, string Ru, string En, string Pl, string De, string Uk) r) => r.De);

		public static readonly Dictionary<string, string> Uk = Build(((string Key, string Ru, string En, string Pl, string De, string Uk) r) => r.Uk);

		private static Dictionary<string, string> Build(Func<(string Key, string Ru, string En, string Pl, string De, string Uk), string> pick)
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>(Table.Length, StringComparer.Ordinal);
			(string, string, string, string, string, string)[] table = Table;
			for (int i = 0; i < table.Length; i++)
			{
				(string, string, string, string, string, string) arg = table[i];
				dictionary[arg.Item1] = pick(arg);
			}
			return dictionary;
		}
	}

	private const string DefaultLanguage = "ru";

	private static volatile string _language = "ru";

	private static volatile IReadOnlyDictionary<string, string> _current = Catalog(_language);

	private static readonly ConcurrentDictionary<string, byte> MissingReported = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);

	public static string Language => _language;

	public static void Init(string? langOverride)
	{
		string obj = (string.IsNullOrWhiteSpace(langOverride) ? "ru" : FromTag(langOverride));
		_current = Catalog(obj);
		_language = obj;
	}

	public static string T(string key)
	{
		return Lookup(_current, key);
	}

	public static string T(string key, params (string Name, object? Value)[] args)
	{
		return Format(T(key), args);
	}

	public static string Ru(string key, params (string Name, object? Value)[] args)
	{
		return Format(Lookup(Dict.Ru, key), args);
	}

	private static string Lookup(IReadOnlyDictionary<string, string> dict, string key)
	{
		if (dict.TryGetValue(key, out string value))
		{
			return value;
		}
		if (MissingReported.TryAdd(key, 0))
		{
			StubLog.Line("[i18n] нет строки «" + key + "» - показан ключ");
		}
		return key;
	}

	private static string FromTag(string tag)
	{
		string text = tag.Trim().Replace('_', '-');
		int num = text.IndexOf('-');
		return Map((num > 0) ? text.Substring(0, num) : text, text);
	}

	private static string Map(string twoLetter, string fullName)
	{
		string text = twoLetter.ToLowerInvariant();
		switch (text)
		{
		case "ru":
		case "en":
		case "pl":
		case "de":
		case "uk":
			return text;
		case "uz":
		case "be":
		case "kk":
		case "ky":
		case "ka":
		case "tg":
		case "hy":
		case "az":
			return "ru";
		case "ro":
			if (!fullName.EndsWith("-MD", StringComparison.OrdinalIgnoreCase))
			{
				return "en";
			}
			return "ru";
		default:
			return "en";
		}
	}

	private static IReadOnlyDictionary<string, string> Catalog(string lang)
	{
		return lang switch
		{
			"en" => (IReadOnlyDictionary<string, string>)Dict.En, 
			"pl" => Dict.Pl, 
			"de" => Dict.De, 
			"uk" => Dict.Uk, 
			_ => Dict.Ru, 
		};
	}

	private static string Format(string template, (string Name, object? Value)[] args)
	{
		if (args == null || args.Length == 0 || template.IndexOf('{') < 0)
		{
			return template;
		}
		StringBuilder stringBuilder = new StringBuilder(template.Length + 32);
		int num = 0;
		while (num < template.Length)
		{
			int num2 = template.IndexOf('{', num);
			int num3 = ((num2 < 0) ? (-1) : template.IndexOf('}', num2 + 1));
			if (num3 < 0)
			{
				stringBuilder.Append(template, num, template.Length - num);
				break;
			}
			stringBuilder.Append(template, num, num2 - num);
			string b = template.Substring(num2 + 1, num3 - num2 - 1);
			bool flag = false;
			for (int i = 0; i < args.Length; i++)
			{
				var (a, obj) = args[i];
				if (string.Equals(a, b, StringComparison.Ordinal))
				{
					stringBuilder.Append(Convert.ToString(obj, CultureInfo.InvariantCulture));
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				stringBuilder.Append(template, num2, num3 - num2 + 1);
			}
			num = num3 + 1;
		}
		return stringBuilder.ToString();
	}
}
