# Miami Graphics 2.4.3: неофициальный улучшенный клиент

Неофициальный улучшенный клиент Miami Graphics 2.4.3 для Windows. Управляемые C# компоненты восстановлены из официальной поставки, а ошибки декомпиляции исправлены, чтобы проект собирался. Оригинальный установщик и файлы программы взяты с сайта [miami-graphics.com](https://miami-graphics.com/).

Здесь C#-код лаунчера, Bridge, Core и вспомогательного процесса MiamiCore. Код получен декомпиляцией, потом в нём поправлены ошибки, которые мешали сборке. Поэтому он отличается от исходного проекта: названия части переменных и комментарии не сохранились. Папки `ui` и `gunsmith` содержат готовый интерфейс из релиза, а не исходники React. Исходник установщика на C# и WPF находится в `Installer`. `mg_core.dll` — нативный модуль Rust из официальной поставки; исходного Rust-проекта в поставке нет, поэтому этот DLL оставлен как был.

## Сборка

Нужны Windows и .NET SDK с поддержкой .NET 8. Зависимости лежат в `dependencies`. Для `System.Drawing.Common` в проекте Core указан путь к Windows Desktop reference pack 8.0.31. Если у тебя другая версия, поправь этот путь в `Core/MiamiGraphics.Core.csproj`.

```powershell
dotnet build "Shell/Miami Graphics.csproj" -c Release
dotnet build "MiamiCore/MiamiCore.csproj" -c Release
```
