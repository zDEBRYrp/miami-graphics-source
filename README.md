# Miami Graphics Source

Исходники Miami Graphics 2.4.1, восстановленные из сборки для Windows. Оригинальный установщик и файлы программы взяты с сайта [miami-graphics.com](https://miami-graphics.com/).

Здесь C#-код лаунчера, Bridge, Core и вспомогательного процесса MiamiCore. Код получен декомпиляцией, потом в нём поправлены ошибки, которые мешали сборке. Поэтому он отличается от исходного проекта: названия части переменных и комментарии не сохранились. Папки `ui` и `gunsmith` содержат готовый интерфейс из релиза, а не исходники React.

## Сборка

Нужны Windows и .NET SDK с поддержкой .NET 8. Зависимости лежат в `dependencies`. Для сборки Shell нужен .NET SDK 10 и Windows Desktop SDK для .NET 8.

```powershell
dotnet build "Shell/Miami Graphics.csproj" -c Release
dotnet build "MiamiCore/MiamiCore.csproj" -c Release
```

Если не хочется скачивать готовый билд, можно попросить LLM-агента собрать программу из исходников этого репозитория.
