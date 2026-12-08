using EgsLibraryImporter.Core;
using EgsLibraryImporter.Core.Importing;
using EgsLibraryImporter.Core.Manifests;
using EgsLibraryImporter.Presentation.Cleanup;
using EgsLibraryImporter.Presentation.Recovery;
using EgsLibraryImporter.Presentation.Verification;

namespace EgsLibraryImporter.Presentation.Text;

/// <summary>
/// Localized texts for unfinished-import recovery, unreadable backup dismissal, leftover cleanup and full file check.
/// </summary>
public static partial class UiText
{
    // ---------------------------------------------------------------- Activities

    public static string ActivityCheckingRecovery => T("Checking unfinished import…", "Проверка незавершённого импорта…", "Перевірка незавершеного імпорту…");

    public static string ActivityRecovering => T("Recovering import…", "Восстановление импорта…", "Відновлення імпорту…");

    public static string ActivityCheckingBackupFolder => T("Checking backup folder…", "Проверка папки бэкапа…", "Перевірка теки бекапу…");

    public static string ActivityRemovingBackupFolder => T("Moving backup to Recycle Bin…", "Отправка бэкапа в Корзину…", "Переміщення бекапу до Кошика…");

    public static string ActivityCheckingLeftovers => T("Checking old folders…", "Проверка старых папок…", "Перевірка старих тек…");

    public static string ActivityCleaningLeftovers => T("Moving old folders to Recycle Bin…", "Отправка старых папок в Корзину…", "Переміщення старих тек до Кошика…");

    public static string ActivityCheckingFiles(string gameName) => T($"Checking files of {gameName}…", $"Проверка файлов: {gameName}…", $"Перевірка файлів: {gameName}…");

    // ---------------------------------------------------------------- Shared

    public static string CheckAgainButton => T("Check again", "Проверить снова", "Перевірити знову");

    /// <summary>The button of an entry in the list of unfinished imports.</summary>
    public static string InterruptedActionButton(InterruptedImportKind kind) => kind switch
    {
        InterruptedImportKind.Interrupted => T("Recover…", "Восстановить…", "Відновити…"),
        InterruptedImportKind.UnreadableRecord => T("Move to Recycle Bin…", "В Корзину…", "Перемістити до Кошика…"),
        _ => kind.ToString(),
    };

    // ---------------------------------------------------------------- Recovery of an unfinished import

    public static string RecoveryCheckingTitle => T("Checking unfinished import…", "Проверяем незавершённый импорт…", "Перевіряємо незавершений імпорт…");

    public static string RecoveryCheckingText => T(
        "Comparing the import record with the current launcher list. Nothing is changed yet.",
        "Сверяем журнал импорта с текущим списком лаунчера. Пока ничего не меняется.",
        "Звіряємо журнал імпорту з поточним списком лаунчера. Поки нічого не змінюється.");

    public static string RecoveryRefusedTitle => T("Can't recover right now", "Сейчас восстановить нельзя", "Зараз відновити не можна");

    public static string RecoveryCheckUnexpectedText => T(
        "An unexpected error happened while checking the unfinished import. Nothing was changed.",
        "При проверке незавершённого импорта произошла ошибка. Ничего не изменено.",
        "Під час перевірки незавершеного імпорту сталася помилка. Нічого не змінено.");

    public static string RecoveryRefusalText(RollbackRefusalKind kind) => kind switch
    {
        RollbackRefusalKind.InvalidBackupId => T("This entry isn't a valid recovery backup.", "Эта запись не является бэкапом для восстановления.", "Цей запис не є бекапом для відновлення."),
        RollbackRefusalKind.BackupNotFound => T("The backup for recovery no longer exists. Check unfinished imports again.", "Бэкап для восстановления не найден. Повторите проверку.", "Бекап для відновлення не знайдено. Повторіть перевірку."),
        RollbackRefusalKind.JournalInvalid => T("Can't read this import's journal to recover it.", "Журнал этого импорта не читается — восстановление невозможно.", "Журнал цього імпорту не читається — відновлення неможливе."),
        RollbackRefusalKind.BackupCorrupt => T("The recovery backup is damaged. Nothing was changed for safety.", "Бэкап для восстановления повреждён. Ничего не изменено.", "Бекап для відновлення пошкоджено. Нічого не змінено."),
        RollbackRefusalKind.RegistryMismatch => T("This unfinished import belongs to another launcher installation.", "Этот незавершённый импорт относится к другой установке лаунчера.", "Цей незавершений імпорт виконувався для іншого встановлення лаунчера."),
        RollbackRefusalKind.RegistryUnavailable => T("Can't read the launcher's installed list for recovery.", "Не удаётся прочитать список лаунчера для восстановления.", "Не вдається прочитати список лаунчера для відновлення."),
        RollbackRefusalKind.LauncherRunning => T("Epic Games Launcher is running. Close it before recovering.", "Epic Games Launcher запущен. Закройте его перед восстановлением.", "Epic Games Launcher запущено. Закрийте його перед відновленням."),
        RollbackRefusalKind.OperationInProgress => T("Another operation is running right now. Wait until it finishes, then recover again.", "Уже идёт другая операция. Дождитесь её завершения и повторите восстановление.", "Уже триває інша операція. Дочекайтеся її завершення й повторіть відновлення."),
        RollbackRefusalKind.SnapshotFailed => T("Couldn't save a safety snapshot before recovery. Check free disk space.", "Не удалось сохранить снимок перед восстановлением. Проверьте место на диске.", "Не вдалося зберегти знімок перед відновленням. Перевірте місце на диску."),
        RollbackRefusalKind.RegistryChanged => T("The launcher list changed while preparing recovery. Make sure the launcher is closed and retry.", "Список игр изменился при подготовке восстановления. Убедитесь, что лаунчер закрыт, и повторите.", "Список ігор змінився під час підготовки відновлення. Переконайтеся, що лаунчер закрито, і повторіть."),
        RollbackRefusalKind.NotIncomplete => T("This import is already finished or recovered.", "Этот импорт уже завершён или восстановлен.", "Цей імпорт уже завершено або відновлено."),
        RollbackRefusalKind.LockUnavailable => T("Couldn't lock recovery. Close other windows of this app and try again.", "Не удалось получить блокировку для восстановления. Закройте другие окна программы.", "Не вдалося отримати блокування для відновлення. Закрийте інші вікна програми."),
        RollbackRefusalKind.RevisionRepairImpossible => T("The launcher's change counter can't be repaired by recovery. See technical details.", "Счётчик изменений лаунчера не поддаётся автоматическому восстановлению. См. технические детали.", "Лічильник змін лаунчера не вдасться відновити автоматично. Див. технічні подробиці."),
        RollbackRefusalKind.AlreadyInLauncher => T(
            "Epic Games Launcher has already added games from this import; recovery doesn't undo that.",
            "Epic Games Launcher уже добавил игры из этого импорта; восстановление такое не отменяет.",
            "Epic Games Launcher уже додав ігри з цього імпорту; відновлення такого не скасовує."),
        _ => kind.ToString(),
    };

    public static string RecoveryConfirmTitle(string timeText) => T($"Recover import from {timeText}?", $"Восстановить импорт от {timeText}?", $"Відновити імпорт від {timeText}?");

    public static string RecoveryConfirmText => T(
        "Recovery reverts unfinished game changes and keeps games that finished completely. The games' own files are not copied, moved or changed; replaced old entries are put back where safe, and temporary files or the small game-name file in .egstore move to the Recycle Bin after a safety backup is saved. Imports unlock afterwards.",
        "Восстановление откатит неполные изменения и сохранит полностью добавленные игры. Файлы игр не копируются, не перемещаются и не изменяются; заменённые старые записи вернутся, когда это безопасно, а временные файлы и служебный файл в .egstore уйдут в Корзину после сохранения бэкапа. Затем импорт разблокируется.",
        "Відновлення скасує неповні зміни й збереже повністю додані ігри. Файли ігор не копіюються, не переміщуються й не змінюються; замінені старі записи повернуться, коли це безпечно, а тимчасові файли та службовий файл у .egstore буде переміщено до Кошика після збереження знімка. Потім імпорт розблокується.");

    public static string RecoveryConfirmNoChangesText => T(
        "Nothing in the launcher list needs fixing. Recovery will simply mark this import as finished so new imports unlock.",
        "В списке лаунчера ничего исправлять не нужно. Восстановление просто закроет эту запись, чтобы разблокировать новые импорты.",
        "У списку лаунчера нічого виправляти не потрібно. Відновлення просто закриє цей запис, щоб розблокувати нові імпорти.");

    public static string RecoveryKeepLauncherClosedNote => T(
        "Keep Epic Games Launcher closed until recovery finishes. It can't be stopped halfway.",
        "Не открывайте Epic Games Launcher до конца восстановления. Его нельзя остановить на середине.",
        "Не відкривайте Epic Games Launcher до завершення відновлення. Його не можна зупинити посередині.");

    public static string RecoveryRevisionRepairNote => T(
        "The launcher's damaged change counter will also be repaired.",
        "Повреждённый счётчик изменений лаунчера также будет восстановлен.",
        "Пошкоджений лічильник змін лаунчера також буде відновлено.");

    public static string RecoveryConfirmButton => T("Recover", "Восстановить", "Відновити");

    /// <summary>One line for a game of a recovery: what happens or happened to it as a whole.</summary>
    public static string RecoveryGameSummary(RecoveryGameRole role, IReadOnlyCollection<RollbackActionStatus> statuses, bool isPlan)
    {
        switch (role)
        {
            case RecoveryGameRole.KeptImported:
                return T("Completed before interruption: kept in launcher", "Успела добавиться до сбоя: остаётся в лаунчере", "Устигла додатися до збою: залишається в лаунчері");
            case RecoveryGameRole.LeftAsIs:
                return isPlan
                    ? T("Left as is (see details)", "Остаётся как есть (см. детали)", "Залишається як є (див. подробиці)")
                    : T("Left as is", "Оставлено как есть", "Залишено як є");
        }

        if (statuses.Any(s => s == RollbackActionStatus.Failed))
        {
            return T("Unfinished changes partly undone", "Неполные изменения отменены частично", "Неповні зміни скасовано частково");
        }

        if (statuses.Any(s => s == RollbackActionStatus.Planned))
        {
            return T("Unfinished changes will be undone", "Неполные изменения будут отменены", "Неповні зміни буде скасовано");
        }

        if (statuses.Any(s => s == RollbackActionStatus.Done))
        {
            return T("Unfinished changes undone", "Неполные изменения отменены", "Неповні зміни скасовано");
        }

        return isPlan
            ? T("Nothing to undo", "Отменять нечего", "Немає чого скасовувати")
            : T("Left as is", "Оставлено как есть", "Залишено як є");
    }

    public static string RecoveryRunningTitle => T("Recovering…", "Восстанавливаем…", "Відновлюємо…");

    public static string RecoveryRunningNote => T(
        "Please wait and don't close the window until recovery finishes.",
        "Подождите и не закрывайте окно до конца восстановления.",
        "Зачекайте й не закривайте вікно до завершення відновлення.");

    public static string RecoveryStarting => T("Starting recovery…", "Запускаем восстановление…", "Запускаємо відновлення…");

    public static string RecoveryPhaseText(RollbackPhase phase) => phase switch
    {
        RollbackPhase.Checking => T("Checking backup and launcher list…", "Проверяем бэкап и список лаунчера…", "Перевіряємо бекап і список лаунчера…"),
        RollbackPhase.CopyingRegistry => T("Saving safety copy…", "Сохраняем текущее состояние…", "Зберігаємо поточний стан…"),
        RollbackPhase.UndoingGame => T("Reverting unfinished game changes…", "Откатываем неполные изменения игры…", "Відкочуємо неповні зміни гри…"),
        RollbackPhase.UpdatingRevision => T("Updating change counter…", "Обновляем счётчик изменений…", "Оновлюємо лічильник змін…"),
        RollbackPhase.Finishing => T("Marking import as recovered…", "Отмечаем импорт восстановленным…", "Позначаємо імпорт відновленим…"),
        _ => phase.ToString(),
    };

    public static string RecoveryProgressText(RollbackProgress progress, LauncherKind launcher = LauncherKind.Eosh)
    {
        if (progress.Phase != RollbackPhase.UndoingGame)
        {
            return RecoveryPhaseText(progress.Phase);
        }

        var counter = _currentLanguage switch
        {
            AppLanguage.Ru => $"{FormatCount(progress.GameNumber)} из {FormatCount(progress.GameCount)}",
            AppLanguage.Uk => $"{FormatCount(progress.GameNumber)} з {FormatCount(progress.GameCount)}",
            _ => $"{FormatCount(progress.GameNumber)} of {FormatCount(progress.GameCount)}",
        };
        var text = _currentLanguage switch
        {
            AppLanguage.Ru => $"Восстановление {GameName(progress.Title, progress.Directory)} ({counter})",
            AppLanguage.Uk => $"Відновлення {GameName(progress.Title, progress.Directory)} ({counter})",
            _ => $"Recovering {GameName(progress.Title, progress.Directory)} ({counter})",
        };
        return progress.Action is { } action
            ? text + ": " + LowerFirst(RollbackActionText(action, launcher)) + "…"
            : text + "…";
    }

    public static string RecoveryOutcomeTitle(RollbackOutcome outcome) => outcome switch
    {
        RollbackOutcome.Completed => T("Import recovered", "Импорт восстановлен", "Імпорт відновлено"),
        RollbackOutcome.Failed => T("Partly recovered", "Восстановлено частично", "Відновлено частково"),
        RollbackOutcome.Refused => T("Nothing was recovered", "Восстановление не выполнено", "Відновлення не виконано"),
        RollbackOutcome.DryRun => T("Nothing changed yet", "Пока ничего не изменено", "Поки нічого не змінено"),
        _ => outcome.ToString(),
    };

    public static string RecoveryOutcomeText(RollbackOutcome outcome) => outcome switch
    {
        RollbackOutcome.Completed => T(
            "Recovery succeeded. Unfinished changes were reverted, completed games stayed, and new imports are unlocked.",
            "Восстановление завершено. Неполные изменения откатились, готовые игры сохранены, импорт снова доступен.",
            "Відновлення завершено. Неповні зміни скасовано, готові ігри збережено, імпорт знову доступний."),
        RollbackOutcome.Failed => T(
            "Some recovery steps failed (see list below). Fix the blocker and recover again to unlock imports.",
            "Часть шагов восстановления не удалась (см. ниже). Устраните причину и повторите, чтобы разблокировать импорт.",
            "Частина кроків відновлення не вдалася (див. нижче). Усуньте причину й повторіть, щоб розблокувати імпорт."),
        RollbackOutcome.Refused => T(
            "A final check stopped recovery. Launcher list wasn't changed.",
            "Финальная проверка остановила восстановление. Список лаунчера не изменился.",
            "Фінальна перевірка зупинила відновлення. Список лаунчера не змінився."),
        RollbackOutcome.DryRun => T("Recovery was only checked; nothing was changed.", "Восстановление только проверено; ничего не изменено.", "Відновлення лише перевірено; нічого не змінено."),
        _ => outcome.ToString(),
    };

    public static string RecoveryUnexpectedTitle => T("Unexpected error during recovery", "Сбой при восстановлении", "Збій під час відновлення");

    public static string RecoveryUnexpectedText => T(
        "An unexpected error occurred during recovery. Rechecking state now.",
        "Во время восстановления произошла ошибка. Перепроверяем состояние.",
        "Під час відновлення сталася помилка. Перевіряємо стан знову.");

    // ---------------------------------------------------------------- Backup folder without a readable record

    public static string DismissCheckingTitle => T("Checking backup folder…", "Проверяем папку бэкапа…", "Перевіряємо теку бекапу…");

    public static string DismissCheckingText => T(
        "Verifying this backup folder before moving. Nothing is changed yet.",
        "Проверяем папку бэкапа. Пока ничего не меняется.",
        "Перевіряємо теку бекапу. Поки нічого не змінюється.");

    public static string DismissRefusedTitle => T("Can't move backup right now", "Сейчас переместить нельзя", "Зараз перемістити не можна");

    public static string DismissCheckUnexpectedText => T(
        "An unexpected error happened while checking the backup folder. Nothing was changed.",
        "При проверке папки бэкапа произошла ошибка. Ничего не изменено.",
        "Під час перевірки теки бекапу сталася помилка. Нічого не змінено.");

    public static string DismissRefusalText(DismissRefusalKind kind) => kind switch
    {
        DismissRefusalKind.InvalidBackupId => T("Not a backup folder created by this app.", "Это не папка бэкапа, созданная программой.", "Це не тека бекапу, створена програмою."),
        DismissRefusalKind.BackupNotFound => T("Backup folder not found anymore. Check unfinished imports again.", "Папка бэкапа уже отсутствует. Повторите проверку.", "Теку бекапу вже не знайдено. Повторіть перевірку."),
        DismissRefusalKind.ReparsePoint => T("Backup folder is a link (junction/symlink) and won't be moved for safety.", "Папка бэкапа является ссылкой и не перемещается для безопасности.", "Тека бекапу є посиланням і не переміщується задля безпеки."),
        DismissRefusalKind.NotABackupFolder => T("Folder doesn't look like a backup copy and won't be moved.", "Папка не похожа на бэкап и не будет перемещена.", "Тека не схожа на бекап, тому її не буде переміщено."),
        DismissRefusalKind.JournalReadable => T("The record is readable now and no longer blocks imports. Check again.", "Журнал теперь читается и больше не блокирует импорт. Проверьте снова.", "Журнал тепер читається й більше не блокує імпорт. Перевірте знову."),
        DismissRefusalKind.OperationInProgress => T("Another operation is running right now. Wait until it finishes.", "Сейчас выполняется другая операция. Подождите завершения.", "Зараз виконується інша операція. Зачекайте завершення."),
        DismissRefusalKind.LockUnavailable => T("Couldn't lock the operation. Close other windows of this app and retry.", "Не удалось получить блокировку. Закройте другие окна программы и повторите.", "Не вдалося отримати блокування. Закрийте інші вікна програми та повторіть."),
        _ => kind.ToString(),
    };

    public static string DismissConfirmTitle => T("Move backup to Recycle Bin?", "Отправить бэкап в Корзину?", "Перемістити бекап до Кошика?");

    public static string DismissConfirmText(string timeText) => T(
        $"This backup from {timeText} has an unreadable record, so it isn't known what an import changed there and new imports are blocked for safety. Moving it to the Recycle Bin only removes this block — it doesn't fix or change the launcher list or game files.",
        $"У бэкапа от {timeText} не читается журнал, поэтому неизвестно, что успел изменить импорт, и новые импорты заблокированы. Перемещение бэкапа в Корзину лишь снимает блокировку и ничего не исправляет в списке лаунчера или файлах игр.",
        $"У бекапу від {timeText} не читається журнал, тому невідомо, що встиг змінити імпорт, і нові імпорти заблоковано. Переміщення бекапу до Кошика лише знімає блокування й нічого не виправляє у списку лаунчера або файлах ігор.");

    public static string DismissCheckLauncherNote => T(
        "Check Epic Games Launcher first to be sure your games look intact. If something looks broken, cancel and keep this folder: it holds a copy of the launcher's list from before that import.",
        "Сначала убедитесь в Epic Games Launcher, что ваши игры в порядке. Если что-то не так, отмените и оставьте эту папку: в ней лежит копия списка лаунчера до того импорта.",
        "Спочатку переконайтеся в Epic Games Launcher, що ваші ігри в порядку. Якщо щось не так, скасуйте й залиште цю теку: у ній лежить копія списку лаунчера до того імпорту.");

    public static string DismissRecycleBinNote => T(
        "Moved to the Recycle Bin as a whole so it can be restored. If Windows can't put it in the Recycle Bin, the program leaves it in place, doesn't delete it, and tells you.",
        "Папка целиком отправляется в Корзину — её можно восстановить. Если Windows не сможет переместить её в Корзину, программа не удалит папку, оставит на месте и сообщит об этом.",
        "Тека цілком переміщується до Кошика — її можна відновити. Якщо Windows не зможе перемістити її до Кошика, програма не видалить теку, залишить на місці й повідомить про це.");

    public static string DismissConfirmButton => T("Move to Recycle Bin", "В Корзину", "Перемістити до Кошика");

    public static string DismissRunningTitle => T("Moving backup to Recycle Bin…", "Отправляем бэкап в Корзину…", "Переміщуємо бекап до Кошика…");

    public static string DismissRunningNote => T(
        "Please wait and don't close the window. Moving files to the Recycle Bin may take a moment.",
        "Подождите и не закрывайте окно. Перемещение в Корзину может занять немного времени.",
        "Зачекайте й не закривайте вікно. Переміщення до Кошика може зайняти трохи часу.");

    public static string DismissStarting => T("Starting…", "Запускаем…", "Запускаємо…");

    public static string DismissProgressText => T("Moving backup folder to Recycle Bin…", "Перемещаем папку бэкапа в Корзину…", "Переміщуємо теку бекапу до Кошика…");

    public static string DismissOutcomeTitle(DismissOutcome outcome, bool unconfirmed) => outcome switch
    {
        DismissOutcome.Recycled when unconfirmed => T("Backup folder removed", "Папка бэкапа исчезла", "Тека бекапу зникла"),
        DismissOutcome.Recycled => T("Backup moved to Recycle Bin", "Бэкап отправлен в Корзину", "Бекап переміщено до Кошика"),
        DismissOutcome.Failed when unconfirmed => T("Move hasn't finished yet", "Перемещение ещё не завершилось", "Переміщення ще не завершилося"),
        DismissOutcome.Failed => T("Couldn't move backup", "Не удалось переместить бэкап", "Не вдалося перемістити бекап"),
        DismissOutcome.Refused => T("Backup wasn't moved", "Бэкап не перемещён", "Бекап не переміщено"),
        DismissOutcome.DryRun => T("Nothing moved yet", "Пока ничего не перемещено", "Поки нічого не переміщено"),
        _ => outcome.ToString(),
    };

    /// <param name="unconfirmed">Windows did not confirm the move outcome.</param>
    public static string DismissOutcomeText(DismissOutcome outcome, bool unconfirmed) => outcome switch
    {
        DismissOutcome.Recycled when unconfirmed => T(
            "The folder is gone, though Windows didn't confirm Recycle Bin placement. Look for it in the Recycle Bin; if it isn't there, Windows removed it without keeping it. Imports are now unlocked.",
            "Папки больше нет на месте, но Windows не подтвердила попадание в Корзину. Проверьте Корзину: если папки там нет, Windows могла удалить её без сохранения. Импорт разблокирован.",
            "Теки вже немає на місці, але Windows не підтвердила потрапляння до Кошика. Перевірте Кошик: якщо теки там немає, Windows могла видалити її без збереження. Імпорт розблоковано."),
        DismissOutcome.Recycled => T(
            "The backup is in the Recycle Bin and no longer blocks imports.",
            "Бэкап в Корзине и больше не блокирует импорт.",
            "Бекап у Кошику й більше не блокує імпорт."),
        DismissOutcome.Failed when unconfirmed => T(
            "Windows didn't finish moving the folder in time. It is still in place for now; check again shortly.",
            "Windows не успела завершить перемещение. Папка пока на месте; проверьте ещё раз чуть позже.",
            "Windows не встигла завершити переміщення. Тека поки на місці; перевірте ще раз трохи згодом."),
        DismissOutcome.Failed => T(
            "Windows couldn't move the folder (a file may be in use). The program didn't delete it; see technical details.",
            "Windows не смогла переместить папку (возможно, файл занят). Программа её не удаляла; см. технические детали.",
            "Windows не змогла перемістити теку (можливо, файл зайнятий). Програма її не видаляла; див. технічні подробиці."),
        DismissOutcome.Refused => T("A final check stopped the move. Nothing was moved.", "Финальная проверка остановила перенос. Ничего не перемещено.", "Фінальна перевірка зупинила переміщення. Нічого не переміщено."),
        DismissOutcome.DryRun => T("Only checked; nothing was moved.", "Выполнена только проверка; ничего не перемещено.", "Виконано лише перевірку; нічого не переміщено."),
        _ => outcome.ToString(),
    };

    public static NotificationSeverity DismissOutcomeSeverity(DismissOutcome outcome, bool unconfirmed) => outcome switch
    {
        DismissOutcome.Recycled => unconfirmed ? NotificationSeverity.Warning : NotificationSeverity.Success,
        DismissOutcome.Failed => unconfirmed ? NotificationSeverity.Warning : NotificationSeverity.Error,
        DismissOutcome.Refused => NotificationSeverity.Warning,
        _ => NotificationSeverity.Info,
    };

    public static string DismissUnexpectedTitle => T("Unexpected error moving backup", "Сбой при переносе бэкапа", "Збій під час переміщення бекапу");

    public static string DismissUnexpectedText => T(
        "An unexpected error happened. Rechecking backup state now.",
        "Произошла непредвиденная ошибка. Перепроверяем состояние бэкапов.",
        "Сталася неочікувана помилка. Перевіряємо стан бекапів.");

    // ---------------------------------------------------------------- Cleanup of old folders

    public static string CleanUpLeftoversButton => T("Move old folders to Recycle Bin…", "Старые папки в Корзину…", "Перемістити старі теки до Кошика…");

    public static string CleanupCheckingTitle => T("Checking old folders…", "Проверяем старые папки…", "Перевіряємо старі теки…");

    public static string CleanupCheckingText => T(
        "Inspecting and measuring leftover folders. Nothing is changed yet.",
        "Проверяем и измеряем оставшиеся старые папки. Пока ничего не меняется.",
        "Перевіряємо й вимірюємо старі теки, що залишилися. Поки нічого не змінюється.");

    public static string CleanupRefusedTitle => T("Can't move old folders right now", "Сейчас очистить нельзя", "Зараз прибрати не можна");

    public static string CleanupCheckUnexpectedText => T(
        "An unexpected error happened while checking old folders. Nothing was changed.",
        "При проверке старых папок произошла ошибка. Ничего не изменено.",
        "Під час перевірки старих тек сталася помилка. Нічого не змінено.");

    /// <summary>Why the whole cleanup, or one folder of it, is refused.</summary>
    public static string CleanupRefusalText(CleanupRefusalKind kind) => kind switch
    {
        CleanupRefusalKind.InvalidBackupId => T("Not a backup created by this app.", "Это не бэкап программы.", "Це не бекап програми."),
        CleanupRefusalKind.BackupNotFound => T("Backup no longer exists, so old folders can't be verified.", "Бэкап уже удалён — подтвердить старые папки нельзя.", "Бекап уже видалено — перевірити старі теки неможливо."),
        CleanupRefusalKind.JournalInvalid => T("Import record can't be read.", "Журнал импорта не читается.", "Журнал імпорту не читається."),
        CleanupRefusalKind.NotInJournal => T("Folder wasn't recorded as a leftover by this import.", "Папка не числится в журнале этого импорта.", "Тека не значиться в журналі цього імпорту."),
        CleanupRefusalKind.TooShallow => T("Folder is a drive root or too shallow; never moved for safety.", "Папка слишком близко к корню диска и не перемещается для безопасности.", "Тека занадто близько до кореня диска і не переміщується задля безпеки."),
        CleanupRefusalKind.OverlapsRegisteredInstall => T("Folder overlaps an active installed game in the launcher.", "Папка пересекается с активной установленной игрой.", "Тека перетинається з активною встановленою грою."),
        CleanupRefusalKind.RegistryUnavailable => T("Can't read launcher installed list to verify safety.", "Не удаётся прочитать список лаунчера для проверки безопасности.", "Не вдається прочитати список лаунчера для перевірки безпеки."),
        CleanupRefusalKind.LauncherRunning => T("Epic Games Launcher is running. Close it first, then check again.", "Epic Games Launcher запущен. Закройте его и проверьте снова.", "Epic Games Launcher запущено. Закрийте його й перевірте знову."),
        CleanupRefusalKind.DoesNotExist => T("Folder no longer exists.", "Папки уже нет на диске.", "Теки вже немає на диску."),
        CleanupRefusalKind.ReparsePoint => T("Folder or its path is a link (junction/symlink); never moved.", "Папка или путь является ссылкой и не перемещается.", "Тека або шлях є посиланням і не переміщується."),
        CleanupRefusalKind.RegistryMismatch => T("Import belonged to another launcher installation.", "Импорт относится к другой установке лаунчера.", "Імпорт виконувався для іншого встановлення лаунчера."),
        CleanupRefusalKind.OperationInProgress => T("Another operation is running right now. Wait until it finishes.", "Сейчас выполняется другая операция. Подождите завершения.", "Зараз виконується інша операція. Зачекайте завершення."),
        CleanupRefusalKind.NotLocalPath => T("Folder isn't on a local drive; skipped for safety.", "Папка не на локальном диске — пропущена для безопасности.", "Тека не на локальному диску — пропущено задля безпеки."),
        CleanupRefusalKind.NotConfirmedByBackup => T("Backup doesn't confirm this folder belonged to the replaced entry.", "Бэкап не подтверждает связь этой папки со старой записью.", "Бекап не підтверджує зв’язок цієї теки зі старим записом."),
        CleanupRefusalKind.NotConfirmedInstallation => T("Folder no longer looks like an old copy of this game. Remove manually if unneeded.", "Папка больше не похожа на старую копию игры. Если она не нужна, удалите вручную.", "Тека більше не схожа на стару копію гри. Якщо вона не потрібна, видаліть вручну."),
        CleanupRefusalKind.CheckFailed => T("Couldn't inspect the folder (access denied or I/O error). See technical details.", "Не удалось проверить папку (нет доступа или ошибка диска). См. технические детали.", "Не вдалося перевірити теку (немає доступу або помилка диска). Див. технічні подробиці."),
        CleanupRefusalKind.LockUnavailable => T("Couldn't lock cleanup. Close other windows of this app and retry.", "Не удалось получить блокировку. Закройте другие окна программы.", "Не вдалося отримати блокування. Закрийте інші вікна програми."),
        CleanupRefusalKind.GameUndone => T("Import of this game was undone, so the old folder is kept.", "Импорт этой игры был отменён, поэтому старая папка сохранена.", "Імпорт цієї гри було скасовано, тому стару теку збережено."),
        CleanupRefusalKind.ChangedBeforeMove => T("Folder changed right before moving, so it was skipped.", "Папка изменилась перед самым переносом и была пропущена.", "Тека змінилася перед самим переміщенням, тому її пропущено."),
        _ => kind.ToString(),
    };

    public static string CleanupConfirmTitle(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => $"Отправить {Plural(count, "old folder", "old folders", "старую папку", "старые папки", "старых папок", "стару теку", "старі теки", "старих тек")} в Корзину?",
        AppLanguage.Uk => $"Перемістити {Plural(count, "old folder", "old folders", "старую папку", "старые папки", "старых папок", "стару теку", "старі теки", "старих тек")} до Кошика?",
        _ => count == 1 ? "Move 1 old folder to Recycle Bin?" : $"Move {FormatCount(count)} old folders to Recycle Bin?",
    };

    public static string CleanupConfirmText => T(
        "These old unfinished copies are no longer used by the launcher. Marked folders go to the Recycle Bin; your imported games stay untouched.",
        "Эти старые незавершённые копии больше не используются лаунчером. Отмеченные папки уйдут в Корзину; ваши импортированные игры не затронуты.",
        "Лаунчер більше не використовує ці старі незавершені копії. Позначені теки буде переміщено до Кошика; ваші імпортовані ігри залишаться недоторканими.");

    public static string CleanupRecycleBinNote => T(
        "Folders are moved to the Recycle Bin so you can restore them. The program never deletes folders itself; it only asks Windows to move them to the Recycle Bin.",
        "Папки отправляются в Корзину — их можно восстановить. Программа сама ничего не удаляет, а только просит Windows переместить их в Корзину.",
        "Теки переміщуються до Кошика — їх можна відновити. Програма сама нічого не видаляє, а лише просить Windows перемістити їх до Кошика.");

    public static string CleanupLargeFolderNote => T(
        "If a folder is too large for the Recycle Bin, Windows leaves it in place instead of deleting it.",
        "Если папка слишком велика для Корзины, она останется на месте и не будет удалена.",
        "Якщо тека завелика для Кошика, вона залишиться на місці й не буде видалена.");

    public static string CleanupKeepLauncherClosedNote => T(
        "Keep Epic Games Launcher closed until finished. Large folders can take a moment.",
        "Не открывайте Epic Games Launcher до завершения. Крупные папки могут переноситься не мгновенно.",
        "Не відкривайте Epic Games Launcher до завершення. Переміщення великих тек може тривати довше.");

    public static string CleanupConfirmButton => T("Move to Recycle Bin", "В Корзину", "Перемістити до Кошика");

    public static string CleanupNothingRecordedTitle => T("No old folders recorded", "Старых папок нет", "Старих тек немає");

    public static string CleanupNothingRecordedText => T(
        "This import didn't leave any old folders. Nothing was changed.",
        "После этого импорта старых папок не осталось. Ничего не изменено.",
        "Після цього імпорту старих тек не залишилося. Нічого не змінено.");

    public static string CleanupNothingMovableTitle => T("No folder can be moved right now", "Сейчас нечего переместить", "Зараз жодну теку не можна перемістити");

    public static string CleanupNothingMovableText => T(
        "None of the old folders passed safety checks right now. See reasons below.",
        "Ни одну из старых папок сейчас нельзя безопасно переместить. Причины ниже.",
        "Жодну зі старих тек зараз не можна безпечно перемістити. Причини нижче.");

    public static string CleanupItemStatusText(CleanupItemStatus status) => status switch
    {
        CleanupItemStatus.Planned => T("Will move to Recycle Bin", "Уйдёт в Корзину", "Буде переміщено до Кошика"),
        CleanupItemStatus.Recycled => T("Moved to Recycle Bin", "В Корзине", "У Кошику"),
        CleanupItemStatus.Refused => T("Kept in place", "Остаётся на месте", "Залишається на місці"),
        CleanupItemStatus.Failed => T("Couldn't move (still in place)", "Не удалось переместить", "Не вдалося перемістити"),
        _ => status.ToString(),
    };

    public static string CleanupUnconfirmedStatusText => T("Gone (Recycle Bin unconfirmed)", "Исчезла (Корзина не подтвердила)", "Зникла (без підтвердження)");

    public static string CleanupPendingStatusText => T("Still in place (move may still finish)", "Пока на месте (перенос может завершиться)", "Поки на місці (переміщення може завершитися)");

    public static string CleanupPendingText => T(
        "Windows didn't finish confirming the move. Check again shortly.",
        "Windows не успела подтвердить перенос. Проверьте ещё раз чуть позже.",
        "Windows не встигла підтвердити переміщення. Перевірте ще раз трохи згодом.");

    public static string CleanupUnconfirmedText => T(
        "The folder is gone, though Windows didn't confirm Recycle Bin placement. Look for it in the Recycle Bin; if it isn't there, Windows removed it without keeping it.",
        "Папки больше нет на месте, но Windows не подтвердила попадание в Корзину. Проверьте Корзину: если папки там нет, Windows могла удалить её без сохранения.",
        "Теки вже немає на місці, але Windows не підтвердила потрапляння до Кошика. Перевірте Кошик: якщо теки там немає, Windows могла видалити її без збереження.");

    public static string CleanupFailedText => T(
        "Windows couldn't move this folder (too large for Recycle Bin or file in use). Nothing was deleted.",
        "Windows не смогла перенести папку (слишком велика для Корзины или файл занят). Ничего не удалено.",
        "Windows не змогла перемістити теку (завелика для Кошика або файл зайнятий). Нічого не видалено.");

    /// <summary>Number of files and size of a folder; "at least" when counting stopped at the limit.</summary>
    public static string CleanupSizeText(int fileCount, long totalBytes, bool isLowerBound)
    {
        var atLeast = isLowerBound ? T("at least ", "минимум ", "щонайменше ") : string.Empty;
        var files = Plural(fileCount, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів");
        return $"{atLeast}{files}, {atLeast}{FormatSize(totalBytes)}";
    }

    public static string CleanupRunningTitle => T("Moving old folders…", "Отправляем старые папки в Корзину…", "Переміщуємо старі теки до Кошика…");

    public static string CleanupRunningNote => T(
        "Please wait and don't close the window until finished.",
        "Подождите и не закрывайте окно до завершения.",
        "Зачекайте й не закривайте вікно до завершення.");

    public static string CleanupStarting => T("Starting…", "Запускаем…", "Запускаємо…");

    public static string CleanupPhaseText(CleanupPhase phase) => phase switch
    {
        CleanupPhase.Checking => T("Reading import record…", "Читаем запись импорта…", "Читаємо журнал імпорту…"),
        CleanupPhase.CheckingFolder => T("Checking old folder…", "Проверяем старую папку…", "Перевіряємо стару теку…"),
        CleanupPhase.MovingFolderToRecycleBin => T("Moving folder to Recycle Bin…", "Перемещаем папку в Корзину…", "Переміщуємо теку до Кошика…"),
        _ => phase.ToString(),
    };

    /// <summary>"Folder N of M" with the folder, for the stages of one folder; the stage otherwise.</summary>
    public static string CleanupProgressText(CleanupProgress progress)
    {
        var counter = _currentLanguage switch
        {
            AppLanguage.Ru => $"{FormatCount(progress.FolderNumber)} из {FormatCount(progress.FolderCount)}",
            AppLanguage.Uk => $"{FormatCount(progress.FolderNumber)} з {FormatCount(progress.FolderCount)}",
            _ => $"{FormatCount(progress.FolderNumber)} of {FormatCount(progress.FolderCount)}",
        };
        return progress.Phase switch
        {
            CleanupPhase.CheckingFolder => T($"Checking folder {counter}: {progress.Path}", $"Проверяем папку {counter}: {progress.Path}", $"Перевіряємо теку {counter}: {progress.Path}"),
            CleanupPhase.MovingFolderToRecycleBin => T($"Moving folder {counter} to Recycle Bin: {progress.Path}", $"В Корзину ({counter}): {progress.Path}", $"До Кошика ({counter}): {progress.Path}"),
            _ => CleanupPhaseText(progress.Phase),
        };
    }

    public static string? CleanupProgressNote(CleanupProgress progress) =>
        progress.Phase == CleanupPhase.MovingFolderToRecycleBin ? RecycleBinMayTakeTime : null;

    public static string CleanupSummaryTitle(CleanupSummaryKind kind) => kind switch
    {
        CleanupSummaryKind.AllMoved => T("Old folders moved to Recycle Bin", "Старые папки в Корзине", "Старі теки в Кошику"),
        CleanupSummaryKind.MovedUnconfirmed => T("Folders removed (move unconfirmed)", "Папки убраны (без подтверждения)", "Теки прибрано (без підтвердження)"),
        CleanupSummaryKind.PartlyMoved => T("Some folders moved to Recycle Bin", "Часть папок отправлена в Корзину", "Частину тек переміщено до Кошика"),
        CleanupSummaryKind.NothingMoved => T("No folder was moved", "Ни одна папка не перемещена", "Жодну теку не переміщено"),
        CleanupSummaryKind.Refused => T("Nothing was moved", "Очистка не выполнена", "Очищення не виконано"),
        _ => kind.ToString(),
    };

    public static string CleanupSummaryText(CleanupSummaryKind kind) => kind switch
    {
        CleanupSummaryKind.AllMoved => T("All marked folders are now in the Recycle Bin.", "Все отмеченные папки перенесены в Корзину.", "Усі позначені теки переміщено до Кошика."),
        CleanupSummaryKind.MovedUnconfirmed => T("Folders are gone, though Windows didn't confirm Recycle Bin for all of them.", "Папки убраны, но Windows не подтвердила Корзину для всех из них.", "Теки прибрано, але Windows не підтвердила, що всі вони потрапили до Кошика."),
        CleanupSummaryKind.PartlyMoved => T("Some folders moved to Recycle Bin; others stayed in place. See list below.", "Часть папок в Корзине, остальные остались на месте. Подробности ниже.", "Частина тек у Кошику, решта залишилася на місці. Подробиці нижче."),
        CleanupSummaryKind.NothingMoved => T("No folder could be moved. See reasons below.", "Ни одну папку не удалось переместить. Причины ниже.", "Жодну теку не вдалося перемістити. Причини нижче."),
        CleanupSummaryKind.Refused => T("A final check stopped cleanup before anything moved.", "Финальная проверка остановила очистку. Ничего не перемещено.", "Фінальна перевірка зупинила очищення. Нічого не переміщено."),
        _ => kind.ToString(),
    };

    public static NotificationSeverity CleanupSummarySeverity(CleanupSummaryKind kind) => kind switch
    {
        CleanupSummaryKind.AllMoved => NotificationSeverity.Success,
        _ => NotificationSeverity.Warning,
    };

    /// <summary>Folders that are gone, but whose move the Recycle Bin did not confirm.</summary>
    public static string CleanupUnconfirmedNote(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => IsSlavicOne(count)
            ? $"{FormatCount(count)} папка исчезла, но Windows не подтвердила попадание в Корзину. Проверьте Корзину: если её там нет, Windows могла удалить её без сохранения."
            : $"{Plural(count, "folder", "folders", "папка", "папки", "папок", "тека", "теки", "тек")} исчезли, но Windows не подтвердила попадание в Корзину. Проверьте Корзину: если их там нет, Windows могла удалить их без сохранения.",
        AppLanguage.Uk => IsSlavicOne(count)
            ? $"{FormatCount(count)} тека зникла, але Windows не підтвердила потрапляння до Кошика. Перевірте Кошик: якщо її там немає, Windows могла видалити її без збереження."
            : $"{Plural(count, "folder", "folders", "папка", "папки", "папок", "тека", "теки", "тек")} зникли, але Windows не підтвердила потрапляння до Кошика. Перевірте Кошик: якщо їх там немає, Windows могла видалити їх без збереження.",
        _ => count == 1
            ? "1 folder is gone, though Windows didn't confirm Recycle Bin placement: it may have been deleted without keeping it. Check the Recycle Bin."
            : $"{FormatCount(count)} folders are gone, though Windows didn't confirm Recycle Bin placement: they may have been deleted without keeping them. Check the Recycle Bin.",
    };

    /// <summary>Folders still in place whose move Windows did not finish or confirm.</summary>
    public static string CleanupPendingNote(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => $"Windows не завершила перенос ({Plural(count, "folder", "folders", "папка", "папки", "папок", "тека", "теки", "тек")}): пока на месте, проверьте чуть позже.",
        AppLanguage.Uk => $"Windows не завершила переміщення ({Plural(count, "folder", "folders", "папка", "папки", "папок", "тека", "теки", "тек")}): поки на місці, перевірте згодом.",
        _ => count == 1
            ? "Windows didn't finish moving 1 folder yet; it is still in place. Check again later."
            : $"Windows didn't finish moving {FormatCount(count)} folders yet; they are still in place. Check again later.",
    };

    /// <summary>Folders shown as movable before the confirmation that were not moved.</summary>
    public static string CleanupShownButNotMovedNote(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => $"Отличие от плана: {Plural(count, "folder", "folders", "папку", "папки", "папок", "теку", "теки", "тек")} из списка не удалось переместить.",
        AppLanguage.Uk => $"Відмінність від плану: {Plural(count, "folder", "folders", "папку", "папки", "папок", "теку", "теки", "тек")} зі списку не вдалося перемістити.",
        _ => count == 1
            ? "Differs from plan: 1 movable folder wasn't moved. See reasons below."
            : $"Differs from plan: {FormatCount(count)} movable folders weren't moved. See reasons below.",
    };

    /// <summary>Folders not shown as movable before confirmation that passed checks later.</summary>
    public static string CleanupNotShownButHandledNote(int count) => _currentLanguage switch
    {
        AppLanguage.Ru => IsSlavicOne(count)
            ? $"Отличие от плана: ещё {FormatCount(count)} папка прошла проверку и была обработана."
            : $"Отличие от плана: ещё {Plural(count, "folder", "folders", "папка", "папки", "папок", "тека", "теки", "тек")} прошли проверку и были обработаны.",
        AppLanguage.Uk => IsSlavicOne(count)
            ? $"Відмінність від плану: ще {FormatCount(count)} тека пройшла перевірку та була оброблена."
            : $"Відмінність від плану: ще {Plural(count, "folder", "folders", "папка", "папки", "папок", "тека", "теки", "тек")} пройшли перевірку та були оброблені.",
        _ => count == 1
            ? "Differs from plan: 1 additional folder passed checks and was processed."
            : $"Differs from plan: {FormatCount(count)} additional folders passed checks and were processed.",
    };

    public static string CleanupRecordNotSavedNote => T(
        "Couldn't update the cleanup record in History. Moved folders stay moved.",
        "Не удалось обновить запись в Истории. Перемещённые папки уже в Корзине.",
        "Не вдалося оновити запис в Історії. Переміщені теки вже в Кошику.");

    public static string CleanupUnexpectedTitle => T("Unexpected error during cleanup", "Сбой при очистке папок", "Збій під час очищення тек");

    public static string CleanupUnexpectedText => T(
        "An unexpected error occurred, so it isn't known which folders were moved. The program never deletes folders itself; it only asks Windows to move them to the Recycle Bin. Refreshing history now.",
        "Произошла непредвиденная ошибка — неизвестно, какие папки успели переместиться. Программа сама ничего не удаляет, а только просит Windows переместить их в Корзину. Обновляем историю.",
        "Сталася неочікувана помилка — невідомо, які теки встигли переміститися. Програма сама нічого не видаляє, а лише просить Windows перемістити їх до Кошика. Оновлюємо історію.");

    // ---------------------------------------------------------------- Full check of a game's files

    public static string FileCheckButton => T("Verify files", "Проверить файлы", "Перевірити файли");

    public static string FileCheckStopButton => T("Stop", "Стоп", "Зупинити");

    public static string FileCheckStartNote => T(
        "Reads every file and compares hashes with the manifest (read-only; can be stopped anytime). For a large game it can take from minutes to hours depending on the drive.",
        "Сверяет хеши всех файлов с манифестом (только чтение, можно остановить в любой момент). Для крупной игры проверка может занять от минут до часов в зависимости от диска.",
        "Звіряє хеші всіх файлів із маніфестом. Файли лише читаються, перевірку можна зупинити будь-коли. Велика гра може перевірятися й кілька годин — залежно від швидкості диска.");

    public static string FileCheckReadingManifest => T("Reading game manifest…", "Читаем манифест игры…", "Читаємо маніфест гри…");

    public static string FileCheckRunningTitle(string gameName) => T($"Checking {gameName}…", $"Проверяем {gameName}…", $"Перевіряємо {gameName}…");

    public static string FileCheckRunningText => T(
        "Comparing file hashes against the manifest. Read-only; stop anytime.",
        "Сверяем хеши файлов с манифестом. На диске ничего не меняется.",
        "Звіряємо хеші файлів із маніфестом. На диску нічого не змінюється.");

    /// <param name="processed">Files done so far (the file being read is the next one).</param>
    public static string FileCheckProgressText(int processed, int total) =>
        processed >= total
            ? _currentLanguage switch
            {
                AppLanguage.Ru => $"Проверено: {Plural(total, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")}",
                AppLanguage.Uk => $"Перевірено: {Plural(total, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")}",
                _ => $"All {Plural(total, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")} checked",
            }
            : _currentLanguage switch
            {
                AppLanguage.Ru => $"Файл {FormatCount(processed + 1)} из {FormatCount(total)}",
                AppLanguage.Uk => $"Файл {FormatCount(processed + 1)} з {FormatCount(total)}",
                _ => $"File {FormatCount(processed + 1)} of {FormatCount(total)}",
            };

    public static string FileCheckProcessedText(long processedBytes, long totalBytes) => _currentLanguage switch
    {
        AppLanguage.Ru => $"Проверено {FormatSize(processedBytes)} из {FormatSize(totalBytes)}",
        AppLanguage.Uk => $"Перевірено {FormatSize(processedBytes)} з {FormatSize(totalBytes)}",
        _ => $"{FormatSize(processedBytes)} of {FormatSize(totalBytes)} checked",
    };

    public static string FileCheckAllGoodTitle => T("All files intact", "Все файлы целые", "Усі файли цілі");

    public static string FileCheckAllGoodText(int fileCount, long totalBytes) => _currentLanguage switch
    {
        AppLanguage.Ru => IsSlavicOne(fileCount)
            ? $"{FormatCount(fileCount)} файл ({FormatSize(totalBytes)}) совпадает с манифестом."
            : $"Все {Plural(fileCount, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")} ({FormatSize(totalBytes)}) совпадают с манифестом.",
        AppLanguage.Uk => IsSlavicOne(fileCount)
            ? $"{FormatCount(fileCount)} файл ({FormatSize(totalBytes)}) збігається з маніфестом."
            : $"Усі {Plural(fileCount, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")} ({FormatSize(totalBytes)}) збігаються з маніфестом.",
        _ => $"All {Plural(fileCount, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")} ({FormatSize(totalBytes)}) match the manifest.",
    };

    public static string FileCheckProblemsTitle => T("Some files differ", "Найдены отличия в файлах", "Знайдено відмінності у файлах");

    public static string FileCheckProblemsText(int total, int missing, int differentSize, int differentContent, int unreadable)
    {
        var parts = new List<string>();
        if (missing > 0)
        {
            parts.Add(T($"{FormatCount(missing)} missing", $"нет: {FormatCount(missing)}", $"бракує: {FormatCount(missing)}"));
        }

        if (differentSize > 0)
        {
            parts.Add(T($"{FormatCount(differentSize)} different size", $"другой размер: {FormatCount(differentSize)}", $"інший розмір: {FormatCount(differentSize)}"));
        }

        if (differentContent > 0)
        {
            parts.Add(T($"{FormatCount(differentContent)} different content", $"изменены: {FormatCount(differentContent)}", $"змінено: {FormatCount(differentContent)}"));
        }

        if (unreadable > 0)
        {
            parts.Add(T($"{FormatCount(unreadable)} unreadable", $"не прочитаны: {FormatCount(unreadable)}", $"не прочитано: {FormatCount(unreadable)}"));
        }

        var checkedFiles = Plural(total, "file", "files", "файла", "файлов", "файлов", "файлу", "файлів", "файлів");
        return _currentLanguage switch
        {
            AppLanguage.Ru => $"Из {checkedFiles}: {string.Join(", ", parts)}. Ничего не изменено.",
            AppLanguage.Uk => $"Із {checkedFiles}: {string.Join(", ", parts)}. Нічого не змінено.",
            _ => $"Of {Plural(total, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")} checked: {string.Join(", ", parts)}. Nothing was changed.",
        };
    }

    public static string FileProblemTitle(FileProblemKind kind, int count) => kind switch
    {
        FileProblemKind.Missing => _currentLanguage switch
        {
            AppLanguage.Ru => $"Отсутствуют: {FormatCount(count)}",
            AppLanguage.Uk => $"Відсутні: {FormatCount(count)}",
            _ => $"{Plural(count, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")} missing",
        },
        FileProblemKind.DifferentSize => _currentLanguage switch
        {
            AppLanguage.Ru => $"Другой размер: {FormatCount(count)}",
            AppLanguage.Uk => $"Інший розмір: {FormatCount(count)}",
            _ => $"{Plural(count, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")} with different size",
        },
        FileProblemKind.DifferentContent => _currentLanguage switch
        {
            AppLanguage.Ru => $"Изменено содержимое: {FormatCount(count)}",
            AppLanguage.Uk => $"Змінено вміст: {FormatCount(count)}",
            _ => $"{Plural(count, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")} with different content",
        },
        FileProblemKind.Unreadable => _currentLanguage switch
        {
            AppLanguage.Ru => $"Не удалось прочитать: {FormatCount(count)}",
            AppLanguage.Uk => $"Не вдалося прочитати: {FormatCount(count)}",
            _ => $"{Plural(count, "file", "files", "файл", "файла", "файлов", "файл", "файли", "файлів")} unreadable",
        },
        _ => kind.ToString(),
    };

    public static string FileProblemExplanation(FileProblemKind kind) => kind switch
    {
        FileProblemKind.Missing => T("Expected in the game folder, but not found.", "Файлы указаны в манифесте, но отсутствуют в папке.", "Файли вказано в маніфесті, але їх немає в теці."),
        FileProblemKind.DifferentSize => T("Size differs from the manifest (e.g. mod, manual edit or interrupted copy).", "Размер отличается от манифеста (мод, замена файла или обрыв копирования).", "Розмір відрізняється від маніфесту (мод, заміна файлу або перерване копіювання)."),
        FileProblemKind.DifferentContent => T("Expected size, but file content differs (modified or damaged).", "Размер совпадает, но содержимое отличается (мод или повреждение).", "Розмір збігається, але вміст відрізняється (мод або пошкодження)."),
        FileProblemKind.Unreadable => T(
            "Couldn't read these files (possibly in use by the game or denied by Windows). Close the game and other programs that may use them, then check again.",
            "Файлы не прочитались (возможно, заняты игрой или нет прав доступа). Закройте игру и другие программы, которые могут их использовать, затем проверьте снова.",
            "Не вдалося прочитати ці файли (можливо, їх використовує гра або Windows не дає доступу). Закрийте гру та інші програми, які можуть їх використовувати, а потім перевірте знову."),
        _ => kind.ToString(),
    };

    public static string FileCheckMoreFiles(int notListed) => T($"…and {FormatCount(notListed)} more.", $"…и ещё {FormatCount(notListed)}.", $"…і ще {FormatCount(notListed)}.");

    public static string FileCheckSizeLine(string relativePath, long expectedBytes, long actualBytes) => T(
        $"{relativePath} ({FormatSize(actualBytes)} instead of {FormatSize(expectedBytes)})",
        $"{relativePath} ({FormatSize(actualBytes)} вместо {FormatSize(expectedBytes)})",
        $"{relativePath} ({FormatSize(actualBytes)} замість {FormatSize(expectedBytes)})");

    /// <summary>What the problems mean for the game and what can be done (no launcher menu labels).</summary>
    public static string FileCheckAdvice(bool isRegistered, bool hasMissingFiles, bool hasSizeMismatches, bool sizeMismatchBlocksImport)
    {
        if (isRegistered)
        {
            return T(
                "This game is already in Epic Games Launcher. If it misbehaves, run the launcher's built-in file check to repair missing or changed files. Note: this also restores the original version of any file you modified on purpose (for example, for a mod).",
                "Игра уже есть в Epic Games Launcher. Если она не запускается или сбоит, запустите встроенную проверку файлов в самом лаунчере. Учтите: проверка вернёт оригиналы всех файлов, изменённых вручную или модами.",
                "Гра вже є в Epic Games Launcher. Якщо вона не запускається або працює нестабільно, запустіть вбудовану перевірку файлів у самому лаунчері. Зверніть увагу: перевірка поверне оригінали всіх файлів, змінених вручну або модами.");
        }

        var sizesBlock = hasSizeMismatches && sizeMismatchBlocksImport;
        var blockers = hasMissingFiles && sizesBlock
            ? T("Missing files and files with a different size block the import with the current settings", "Отсутствующие файлы и файлы другого размера блокируют импорт при текущих настройках", "Відсутні файли та файли іншого розміру блокують імпорт за поточних налаштувань")
            : hasMissingFiles
                ? T("Missing files block the import", "Отсутствующие файлы блокируют импорт", "Відсутні файли блокують імпорт")
                : sizesBlock
                    ? T("Files with a different size block the import with the current settings", "Файлы другого размера блокируют импорт при текущих настройках", "Файли іншого розміру блокують імпорт за поточних налаштувань")
                    : null;

        var others = sizeMismatchBlocksImport
            ? T(
                "Files with different content or read errors don't block the import; they are only warnings. After importing, the launcher's own file check can repair them.",
                "Файлы с другим содержимым или ошибкой чтения не блокируют импорт. После добавления их можно починить встроенной проверкой лаунчера.",
                "Файли з іншим вмістом або помилкою читання не блокують імпорт. Після додавання їх можна полагодити вбудованою перевіркою лаунчера.")
            : T(
                "Files with a different size or content, or read errors, don't block the import (e.g. mods). After importing, the launcher's own file check can repair them if needed.",
                "Файлы другого размера, с другим содержимым или ошибкой чтения не блокируют импорт (например, моды). После добавления их можно починить встроенной проверкой лаунчера.",
                "Файли іншого розміру, з іншим вмістом або помилкою читання не блокують імпорт (наприклад, моди). Після додавання їх можна полагодити вбудованою перевіркою лаунчера.");

        return blockers is null
            ? others
            : blockers + T(": finish copying the game, then rescan. ", ": докопируйте недостающие файлы и обновите поиск. ", ": докопіюйте відсутні файли й оновіть пошук. ") + others;
    }

    public static string FileCheckCancelledTitle => T("File check stopped", "Проверка остановлена", "Перевірку зупинено");

    public static string FileCheckCancelledText => T(
        "Stopped before finishing. Nothing was changed; you can restart it anytime.",
        "Проверка остановлена до завершения. Ничего не изменено.",
        "Перевірку зупинено до завершення. Нічого не змінено.");

    public static string FileCheckFailedTitle => T("Couldn't check files", "Не удалось проверить файлы", "Не вдалося перевірити файли");

    public static string FileCheckManifestErrorText(ManifestErrorKind kind)
    {
        var problem = kind switch
        {
            ManifestErrorKind.NotAManifest => T("Manifest isn't in the expected format", "Манифест имеет неожиданный формат", "Маніфест має несподіваний формат"),
            ManifestErrorKind.JsonManifestUnsupported => T("Manifest uses an old unsupported format", "Манифест в старом неподдерживаемом формате", "Маніфест у старому непідтримуваному форматі"),
            ManifestErrorKind.EncryptedUnsupported => T("Manifest is encrypted and can't be read", "Манифест зашифрован и не читается", "Маніфест зашифровано й не читається"),
            ManifestErrorKind.HashMismatch => T("Manifest checksum failed (file is damaged)", "Манифест повреждён (не сходится контрольная сумма)", "Маніфест пошкоджено (не збігається контрольна сума)"),
            ManifestErrorKind.TooLarge => T("Manifest exceeds the safe size limit", "Манифест превышает допустимый размер", "Маніфест перевищує допустимий розмір"),
            ManifestErrorKind.Corrupt => T("Manifest is damaged or truncated", "Манифест повреждён или обрезан", "Маніфест пошкоджено або обрізано"),
            ManifestErrorKind.UnsafeFilePath => T("Manifest lists an unsafe file path", "Манифест содержит небезопасный путь", "Маніфест містить небезпечний шлях"),
            ManifestErrorKind.InvalidFileName => T("Manifest filename isn't valid", "Некорректное имя файла манифеста", "Некоректна назва файлу маніфесту"),
            _ => kind.ToString(),
        };
        return problem + T(", so files can't be checked. Nothing was changed. Rescan to refresh.", ", поэтому проверить файлы нельзя. Ничего не изменено. Обновите поиск.", ", тому перевірити файли неможливо. Нічого не змінено. Оновіть пошук.");
    }

    public static string FileCheckManifestUnreadableText => T(
        "Couldn't open the game's manifest (moved or deleted since scanning). Rescan and try again.",
        "Не удалось открыть манифест игры (возможно, перемещён или удалён). Обновите поиск и повторите.",
        "Не вдалося відкрити маніфест гри (можливо, переміщено або видалено). Оновіть пошук і повторіть.");

    public static string FileCheckUnexpectedText => T(
        "An unexpected error occurred while checking files. Nothing was changed.",
        "При проверке файлов произошла ошибка. Ничего не изменено.",
        "Під час перевірки файлів сталася помилка. Нічого не змінено.");

    // ---------------------------------------------------------------- Technical details (labels; values come from the core)

    public static string DetailPreRecoveryCopy => T("Pre-recovery snapshot", "Снимок до восстановления", "Знімок до відновлення");

    public static string DetailRecordProblem => T("Record problem", "Проблема журнала", "Проблема журналу");

    public static string DetailRefusal => T("Refused", "Причина отказа", "Причина відмови");

    public static string DetailMissingFile => T("Missing", "Отсутствует", "Відсутній");

    public static string DetailDifferentSize => T("Different size", "Другой размер", "Інший розмір");

    public static string DetailDifferentContent => T("Different content", "Другое содержимое", "Інший вміст");

    public static string DetailUnreadableFile => T("Unreadable", "Не читается", "Не читається");

    public static string DetailUnexpectedDismissTrialOutcome(DismissOutcome outcome) =>
        TechnicalLine(T("Unexpected check outcome", "Неожиданный итог проверки", "Несподіваний підсумок перевірки"), outcome.ToString());

    public static string DetailPathAndReason(string path, string reason) => path + " - " + reason;

    public static string DetailSizes(string path, long expectedBytes, long actualBytes) =>
        string.Format(Culture, T("{0}: {1:N0} bytes expected, {2:N0} bytes found", "{0}: ожидалось {1:N0} Б, найдено {2:N0} Б", "{0}: очікувалося {1:N0} Б, знайдено {2:N0} Б"), path, expectedBytes, actualBytes);

    public static string DetailChecksums(string path, string expectedSha1, string actualSha1) =>
        T($"{path}: SHA-1 {expectedSha1} expected, {actualSha1} found", $"{path}: SHA-1 ожидался {expectedSha1}, получен {actualSha1}", $"{path}: очікувано SHA-1 {expectedSha1}, отримано {actualSha1}");

    /// <summary>One folder of a cleanup as a technical line.</summary>
    public static string DetailCleanupItem(CleanupItem item) =>
        TechnicalLine(
            item.RefusalKind is { } kind ? $"{item.Status} ({kind})" : item.Status.ToString(),
            item.Reason is null ? item.Path : DetailPathAndReason(item.Path, item.Reason));
}
