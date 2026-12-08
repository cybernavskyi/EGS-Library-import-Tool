using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Catalog;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Scanning;

namespace EgsLibraryImporter.Presentation.Text;

/// <summary>
/// Texts that depend on the launcher found: the new Epic Games Launcher (it imports <c>.item</c> files when it starts),
/// the launcher with the EOSH registry (the texts of the other files), or none.
/// </summary>
public static partial class UiText
{
    /// <summary>D8: what to do after an import for the new launcher.</summary>
    public static string Eglv2LauncherStartHint => T(
        "Start the launcher (if it's open, quit it from its icon next to the clock and open it again). The games will appear by themselves.",
        "Запустите лаунчер (если открыт — выйдите через значок у часов и откройте снова), игры появятся сами.",
        "Запустіть лаунчер (якщо він відкритий — вийдіть через значок біля годинника й відкрийте знову), ігри з’являться самі.");

    /// <summary>The hint shown after a successful import, for the launcher it was written for.</summary>
    public static string LauncherStartHintFor(LauncherKind launcher) =>
        launcher == LauncherKind.Eglv2 ? Eglv2LauncherStartHint : LauncherStartHint;

    // ---------------------------------------------------------------- Game statuses

    public static string StatusLabel(GameStatus status, MancpnState mancpnState, LauncherKind launcher) =>
        launcher == LauncherKind.None && status == GameStatus.LauncherListUnavailable
            ? T("Launcher not found", "Лаунчер не найден", "Лаунчер не знайдено")
            : StatusLabel(status, mancpnState);

    public static string StatusExplanation(GameStatus status, MancpnState mancpnState, LauncherKind launcher) => (launcher, status) switch
    {
        (LauncherKind.None, GameStatus.LauncherListUnavailable) => T(
            "Epic Games Launcher's data wasn't found on this computer, so the game can't be added yet.",
            "На этом компьютере не найдены данные Epic Games Launcher, поэтому добавить игру пока нельзя.",
            "На цьому комп’ютері не знайдено даних Epic Games Launcher, тому додати гру поки не можна."),
        (LauncherKind.Eglv2, GameStatus.ConflictBlocked) => T(
            "The launcher already lists this game in another folder. The program never replaces entries of the new launcher.",
            "Лаунчер уже числит эту игру в другой папке. Записи нового лаунчера программа не заменяет.",
            "Лаунчер уже має цю гру в іншій теці. Записи нового лаунчера програма не замінює."),
        _ => StatusExplanation(status, mancpnState),
    };

    public static string StatusAction(GameStatus status, MancpnState mancpnState, LauncherKind launcher) => (launcher, status) switch
    {
        (LauncherKind.None, GameStatus.LauncherListUnavailable) => T(
            "Install Epic Games Launcher, start it, sign in, close it and search again.",
            "Установите Epic Games Launcher, запустите его, войдите в аккаунт, закройте и повторите поиск.",
            "Встановіть Epic Games Launcher, запустіть його, увійдіть в акаунт, закрийте та повторіть пошук."),
        (LauncherKind.Eglv2, GameStatus.Ready) => T(
            "Keep it checked and click Import. The game appears in the launcher after its next start, without downloading again.",
            "Оставьте галочку и нажмите «Импортировать»: игра появится в лаунчере после его следующего запуска, без повторной загрузки.",
            "Залиште позначку й натисніть «Імпортувати»: гра з’явиться в лаунчері після його наступного запуску, без повторного завантаження."),
        (LauncherKind.Eglv2, GameStatus.ConflictBlocked) => T(
            "If the other folder no longer exists, start the launcher and close it: it drops that entry itself. Then search again. If both copies exist, uninstall the other one in the launcher (this deletes its files) and search again.",
            "Если другой папки уже нет, запустите лаунчер и закройте его: он сам уберёт эту запись. Затем повторите поиск. Если есть обе копии, удалите другую через лаунчер (её файлы будут стёрты) и повторите поиск.",
            "Якщо іншої теки вже немає, запустіть лаунчер і закрийте його: він сам прибере цей запис. Потім повторіть пошук. Якщо є обидві копії, видаліть іншу через лаунчер (її файли буде стерто) і повторіть пошук."),
        (LauncherKind.Eglv2, GameStatus.Unidentified) => T(
            "The program can't tell which game this is. Install or repair it through Epic Games Launcher.",
            "Программа не может определить, что это за игра. Установите или восстановите её через Epic Games Launcher.",
            "Програма не може визначити, що це за гра. Встановіть або відновіть її через Epic Games Launcher."),
        _ => StatusAction(status, mancpnState),
    };

    // ---------------------------------------------------------------- Scan notices

    public static Notification Eglv2ListUnavailableNotice(string listPath, string? error) => new(
        NotificationSeverity.Error,
        T("Can't read launcher installed list", "Не удаётся прочитать список установленных игр", "Не вдається прочитати список встановлених ігор"),
        T(
            "Importing is unavailable until the launcher's list of installed games can be read. Start Epic Games Launcher, close it and search again.",
            "Импорт недоступен, пока не читается список установленных игр лаунчера. Запустите Epic Games Launcher, закройте его и повторите поиск.",
            "Імпорт недоступний, доки не читається список встановлених ігор лаунчера. Запустіть Epic Games Launcher, закрийте його й повторіть пошук."),
        Lines(new[]
        {
            TechnicalLine(T("Installed list file", "Файл списка игр", "Файл списку ігор"), listPath),
            TechnicalLine(DetailReason, error ?? "-"),
        }));

    public static Notification Eglv2UnreadableItemsNotice(IReadOnlyList<string> fileNames) => new(
        NotificationSeverity.Warning,
        T("Some files waiting for the launcher are unreadable", "Часть файлов для лаунчера не читается", "Частина файлів для лаунчера не читається"),
        _currentLanguage switch
        {
            AppLanguage.Ru => $"В папке Manifests лаунчера не читаются файлы: {FormatCount(fileNames.Count)}. Программа их не трогает; остальные игры можно импортировать.",
            AppLanguage.Uk => $"У теці Manifests лаунчера не читаються файли: {FormatCount(fileNames.Count)}. Програма їх не чіпає; решту ігор можна імпортувати.",
            _ => $"{Plural(fileNames.Count, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")} in the launcher's Manifests folder couldn't be read. They are left untouched; other games can still be imported.",
        },
        Lines(fileNames));

    /// <summary>The new launcher keeps no game catalog this program can read: names come from the folders.</summary>
    public static Notification Eglv2CatalogNotice(CatalogState state, string? error, string path) => new(
        NotificationSeverity.Info,
        T("Game names are taken from folders", "Названия игр взяты из папок", "Назви ігор узято з тек"),
        T(
            "The new Epic Games Launcher doesn't keep the game catalog this program used to read, so names and add-ons are shown as found on disk. Whether a game belongs to your account can't be checked here.",
            "Новый Epic Games Launcher не хранит каталог игр, который раньше читала программа, поэтому названия и дополнения показаны по данным на диске. Принадлежит ли игра вашему аккаунту, здесь проверить нельзя.",
            "Новий Epic Games Launcher не зберігає каталог ігор, який раніше читала програма, тому назви й доповнення показано за даними на диску. Чи є гра на вашому акаунті, тут перевірити не можна."),
        Lines(new[] { TechnicalLine(T("Catalog file", "Файл каталога", "Файл каталогу"), path), TechnicalLine(DetailReason, error ?? state.ToString()) }));

    public static Notification PendingLauncherImportNotice(int count) => new(
        NotificationSeverity.Info,
        T("Games waiting for the launcher", "Игры ждут запуска лаунчера", "Ігри чекають запуску лаунчера"),
        _currentLanguage switch
        {
            AppLanguage.Ru => $"Для лаунчера уже подготовлено игр: {FormatCount(count)}. {Eglv2LauncherStartHint}",
            AppLanguage.Uk => $"Для лаунчера вже підготовлено ігор: {FormatCount(count)}. {Eglv2LauncherStartHint}",
            _ => $"{Plural(count, "game is", "games are", "игра", "игры", "игр", "гра", "гри", "ігор")} already prepared for the launcher. {Eglv2LauncherStartHint}",
        });

    // ---------------------------------------------------------------- Import

    public static string ImportPlanningErrorText(ImportPlanningErrorKind kind, LauncherKind launcher) => (launcher, kind) switch
    {
        (LauncherKind.Eglv2, ImportPlanningErrorKind.RegistryUnavailable) => T(
            "Can't read the launcher's list of installed games. Start Epic Games Launcher, close it and search again.",
            "Не удаётся прочитать список установленных игр лаунчера. Запустите Epic Games Launcher, закройте его и повторите поиск.",
            "Не вдається прочитати список встановлених ігор лаунчера. Запустіть Epic Games Launcher, закрийте його й повторіть пошук."),
        _ => ImportPlanningErrorText(kind),
    };

    public static string UndoThisImportTextFor(LauncherKind launcher) => launcher == LauncherKind.Eglv2
        ? T(
            "You can undo this import until the launcher starts: the prepared files go to the Recycle Bin. Once the launcher has added the games, the program can't undo it.",
            "Этот импорт можно отменить, пока лаунчер не запущен: подготовленные файлы уйдут в Корзину. Когда лаунчер уже добавил игры, программа это не отменяет.",
            "Цей імпорт можна скасувати, доки лаунчер не запущено: підготовлені файли буде переміщено до Кошика. Коли лаунчер уже додав ігри, програма цього не скасовує.")
        : UndoThisImportText;

    // ---------------------------------------------------------------- Undo and recovery

    public static string RollbackConfirmTextFor(LauncherKind launcher) => launcher == LauncherKind.Eglv2
        ? T(
            "The files prepared for the launcher move to the Recycle Bin, so the launcher won't add these games when it starts. The small game-name file added inside .egstore moves there too. The games' own files stay untouched; you can import them again later.",
            "Файлы, подготовленные для лаунчера, уйдут в Корзину, и при запуске он эти игры не добавит. Служебный файл в .egstore тоже уйдёт в Корзину. Файлы самих игр остаются нетронутыми; игры можно будет импортировать снова.",
            "Файли, підготовлені для лаунчера, буде переміщено до Кошика, і під час запуску він ці ігри не додасть. Службовий файл у .egstore теж буде переміщено до Кошика. Файли самих ігор залишаться недоторканими; ігри можна буде імпортувати знову.")
        : RollbackConfirmText;

    public static string RecoveryConfirmTextFor(LauncherKind launcher) => launcher == LauncherKind.Eglv2
        ? T(
            "Recovery moves the files prepared for the launcher for unfinished games to the Recycle Bin, together with temporary files and the small game-name file in .egstore, and keeps games that finished completely. The games' own files are not changed. Imports unlock afterwards.",
            "Восстановление отправит в Корзину файлы для лаунчера, созданные для незавершённых игр, вместе с временными файлами и служебным файлом в .egstore, а полностью добавленные игры оставит. Файлы самих игр не меняются. Затем импорт разблокируется.",
            "Відновлення перемістить до Кошика файли для лаунчера, створені для незавершених ігор, разом із тимчасовими файлами та службовим файлом у .egstore, а повністю додані ігри залишить. Файли самих ігор не змінюються. Потім імпорт розблокується.")
        : RecoveryConfirmText;

    public static string RollbackActionText(RollbackActionKind kind, LauncherKind launcher) =>
        launcher == LauncherKind.Eglv2 && kind == RollbackActionKind.RecycleEntry
            ? T(
                "Remove the file waiting for the launcher (moves to Recycle Bin)",
                "Убрать файл, который ждёт лаунчер (уйдёт в Корзину)",
                "Прибрати файл, що чекає на лаунчер (буде переміщено до Кошика)")
            : RollbackActionText(kind);
}
