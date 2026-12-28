# Copilot Instructions

## Рекомендации по проекту
- User prefers and uses C# 12 collection expressions (using `[]` to initialize collections like `Dictionary<Type, Type>`) and their project targets C# 12 / .NET 8+.

## Инструменты Visual Studio
- `get_projects_in_solution` может отсутствовать у основного агента: Visual Studio выдаёт его только субагентам. Это не поломка и не повод останавливаться.
- Если навык или инструкция требует этот инструмент, а он отсутствует, вызвать его через субагента `code-testing-vs:code-testing-implementer` (задача только на чтение: вызвать инструмент и вернуть вывод).
- Если субагент недоступен, проверить сохранённый состав решения командой `dotnet sln Runia.slnx list` и продолжить, отметив это в отчёте.
- Тесты лежат в соседнем проекте `..\Runia.Tests` (уже включён в `Runia.slnx`); новый тестовый проект не создавать.