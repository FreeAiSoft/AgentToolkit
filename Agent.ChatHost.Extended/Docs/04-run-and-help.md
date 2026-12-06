# 4. Запуск и режим Help

## Сборка и запуск

```powershell
dotnet run --project Agent.ChatHost.Extended/Agent.ChatHost.Extended.csproj
```

## Режим Help

1. Откройте вкладку **Chat**.
2. Переключите режим на **Help** (Plan / Act / Help).
3. Задайте вопрос — агент ответит по документации этой папки `Docs`.

## Проверка документации

- Кнопка с иконкой книги открывает оверлей **Documentation**, который рендерит
  ту же склейку `Docs/*.md`, что и режим Help.
- Если оверлей показывает документы — режим Help их видит.

## Диагностический запуск

```powershell
dotnet run --project Agent.ChatHost.Extended/Agent.ChatHost.Extended.csproj -- -test-settings-scrollbar
```

## Логи

- Основной файл: `<repo-root>\logs\agent-chat-host-extended.log`.
- Fallback (вне репозитория): `%LocalAppData%\AgentChatHost.Extended\logs\agent-chat-host-extended.log`.
