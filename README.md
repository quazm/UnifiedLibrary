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

### Опционально: обход кэширования 404-постеров

Если диски с медиатекой иногда отключаются, браузер может закэшировать `404` для постеров и не подгружать их даже после включения дисков. Чтобы сбрасывать кэш **только для упавших (404) картинок**, не ломая кэширование обычных постеров, добавьте правило в **Dashboard → Plugins → File Transformation**:


   - **Filename Pattern:** `index.html`
   - **Search String:** `</body>`
   - **Replacement String:**
     ```html
     <script>(function(){const K='_jb_404',t=Date.now(),MAX=1000,TTL=2592e6;let m={},st=0;try{m=JSON.parse(localStorage.getItem(K)||'{}')}catch(e){}const prune=()=>{for(const k in m)if(!m[k]||t-(m[k].v||0)>TTL)delete m[k];const ks=Object.keys(m);if(ks.length>MAX){ks.sort((a,b)=>(m[a].v||0)-(m[b].v||0));for(let i=0;i<ks.length-MAX;i++)delete m[ks[i]];}};prune();const save=()=>{clearTimeout(st);st=setTimeout(()=>{prune();try{localStorage.setItem(K,JSON.stringify(m))}catch(e){const ks=Object.keys(m).sort((a,b)=>(m[a].v||0)-(m[b].v||0));for(let i=0;i<Math.ceil(ks.length/2);i++)delete m[ks[i]];try{localStorage.setItem(K,JSON.stringify(m))}catch(e2){}}},300);};const norm=u=>{try{return new URL(u,location.href).href}catch(e){return u||''}};const base=u=>norm(u).replace(/([?&])_jb=\d+/,'').replace(/[?&]$/,'');const ok=u=>typeof u==='string'&&(u.includes('/Items/')||u.includes('/Users/')||u.includes('/Branding/'));function f(u){if(!ok(u)||u.includes('_jb='))return u;const b=base(u),r=m[b];if(!r)return u;const v=r.ok?r.v:t;if(!r.ok){r.v=v;save();}return u+(u.includes('?')?'&':'?')+'_jb='+v;}function p(el){if(!el||el.nodeType!==1)return;if(el.hasAttribute('data-src'))el.setAttribute('data-src',f(el.getAttribute('data-src')));if(el.style&&el.style.backgroundImage&&el.style.backgroundImage.includes('url(')){el.style.backgroundImage=el.style.backgroundImage.replace(/url\((['"]?)(.*?)\1\)/g,(x,q,u)=>'url('+q+f(u)+q+')');}if(el.tagName==='IMG'&&el.src)el.src=f(el.src);}try{new PerformanceObserver(l=>{for(const e of l.getEntries()){if(!ok(e.name))continue;const b=base(e.name);if(e.responseStatus===404){m[b]={v:t,ok:0};save();}else if(e.responseStatus===200&&e.name.includes('_jb=')&&m[b]&&!m[b].ok){m[b].ok=1;save();}}}).observe({type:'resource',buffered:true});}catch(e){}const o=new MutationObserver(ms=>{for(const x of ms)for(const n of x.addedNodes)if(n.nodeType===1){p(n);if(n.querySelectorAll)n.querySelectorAll('[data-src],[style*="background-image"],img').forEach(p);}});const go=()=>{document.querySelectorAll('[data-src],[style*="background-image"],img').forEach(p);o.observe(document.body,{childList:true,subtree:true});};document.body?go():document.addEventListener('DOMContentLoaded',go);})();</script></body>


*(Скрипт отслеживает `404` через `PerformanceObserver`, хранит список до 1000 записей с автоочисткой через 30 дней в `localStorage` и подставляет `&_jb=` только для упавших картинок. После того как диск включён и картинка загрузилась с `200 OK`, она снова кэшируется браузером).*
```[cite: 2]