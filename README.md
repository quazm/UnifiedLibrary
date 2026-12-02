AI generated. VS 2026.
Тестировалось в Jellyfin 12.4.0 + File Transformation (нужно поставить плагин, предварительно добавив репозиторий `https://www.iamparadox.dev/jellyfin/plugins/manifest.json`).

### Установка

Скопируйте файлы из релиза в папку плагинов `<Server_Data>\plugins\UnifiedLibrary\`:
- `UnifiedLibrary.dll`
- `unifiedPage.external.html`

Перезапустите Jellyfin. После запуска в верхнем меню появится вкладка **«Все фильмы»**.

### Настройка

При первом запуске создастся конфиг `<Server_Data>\plugins\configurations\UnifiedLibrary.xml` (если он не заполнен, на странице «Все фильмы» отобразится список доступных библиотек с готовым XML для копирования).

Добавьте в `IncludedLibraryIds` GUID библиотек (можно взять из URL при открытии конкретной библиотеки), которые нужно объединить:

```xml
<?xml version="1.0" encoding="utf-8"?>
<PluginConfiguration xmlns:xsd="[http://www.w3.org/2001/XMLSchema](http://www.w3.org/2001/XMLSchema)" xmlns:xsi="[http://www.w3.org/2001/XMLSchema-instance](http://www.w3.org/2001/XMLSchema-instance)">
  <Enabled>true</Enabled>
  <IncludedLibraryIds>
    <string>f137a2dd21bbc1b99aa5c0f6bf02a805</string>
    <string>4c758bc444f5dbf2a974b56ace5618aa</string>
    <string>f8019b455f0398d647f592d2c52cf6f2</string>
    <string>b16a6d3d991193b943cd6e27bb0c6650</string>
    <string>1788765f5851298a771ce0a13c045920</string>
  </IncludedLibraryIds>
  <IncludedItemTypes>
    <BaseItemKind>Movie</BaseItemKind>
  </IncludedItemTypes>
  <DefaultPageSize>100</DefaultPageSize>
</PluginConfiguration>