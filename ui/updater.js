/* The page never fetches downloads. It displays the read-only status from Windows. */
const qmUpdateButton=document.createElement('button');
qmUpdateButton.type='button';
qmUpdateButton.id='qmUpdateButton';
qmUpdateButton.className='pill qm-updates';
qmUpdateButton.hidden=true;
qmUpdateButton.setAttribute('aria-haspopup','dialog');
document.getElementById('tourHelp').before(qmUpdateButton);
const qmUpdateSettings=document.createElement('button');
qmUpdateSettings.type='button';qmUpdateSettings.id='qmUpdateSettings';qmUpdateSettings.className='pill';qmUpdateSettings.hidden=true;
qmUpdateSettings.setAttribute('aria-haspopup','dialog');
document.querySelector('.adv').append(qmUpdateSettings);
const qmUpdateBox=document.createElement('dialog');
qmUpdateBox.id='qmUpdateBox';qmUpdateBox.setAttribute('aria-labelledby','qmUpdateTitle');
qmUpdateBox.innerHTML='<div class="qm-modal-form"><div id="qmUpdateTitle" role="heading" aria-level="2"></div><p id="qmUpdateVersion"></p><p id="qmUpdateInfo" role="status"></p><section class="qm-release"><h3 id="qmReleaseTitle"></h3><div id="qmReleaseNotes" tabindex="0"></div></section><label class="qm-field"><span id="qmUpdateAutoLabel"></span><input type="checkbox" id="qmUpdateAuto"></label><footer class="qm-modal-actions"><button type="button" class="pill" id="qmUpdateClose"></button><button type="button" class="pill" id="qmUpdateCheck"></button><button type="button" class="pill primary" id="qmUpdateInstall" hidden></button></footer></div>';
document.body.append(qmUpdateBox);
const qmUpdateNotice=document.createElement('aside');
qmUpdateNotice.id='qmUpdateNotice';qmUpdateNotice.hidden=true;qmUpdateNotice.setAttribute('aria-label','QuietMix');
qmUpdateNotice.innerHTML='<span class="qm-update-spark" aria-hidden="true">✦</span><div class="qm-update-toast-copy"><strong id="qmUpdateHeadline" role="status"></strong><p id="qmUpdateSummary"></p><button id="qmUpdateDetails" class="pill" type="button"></button></div><button id="qmUpdateDismiss" class="pill" type="button">×</button>';
document.body.append(qmUpdateNotice);
const qmU=id=>document.getElementById(id);
let qmUpdateStatus=null, qmNotified=null, qmFocusReturn=null;
function qmShowUpdate(e){
 if(qmUpdateBox.open)return;
 qmFocusReturn=e?.currentTarget||qmUpdateButton;
 qmUpdateNotice.hidden=true;
 qmUpdateBox.classList.toggle('dark',state?.dark===true);qmUpdateBox.showModal();
}
qmUpdateButton.onclick=qmUpdateSettings.onclick=qmU('qmUpdateDetails').onclick=qmShowUpdate;
qmU('qmUpdateDismiss').onclick=()=>{qmUpdateNotice.hidden=true;};
qmU('qmUpdateClose').onclick=()=>qmUpdateBox.close();
qmUpdateBox.onclose=()=>{(qmFocusReturn?.closest('[hidden]')?qmUpdateButton:qmFocusReturn)?.focus();};
qmU('qmUpdateCheck').onclick=()=>post('updateCheck');
qmU('qmUpdateInstall').onclick=()=>post('updateInstall');
qmU('qmUpdateAuto').onchange=e=>post('updateAuto',{value:e.target.checked?1:0});

function qmReleaseLines(value){
 // Plain text only: never load HTML, images or links from a publisher's notes.
 return String(value||'').replace(/\r/g,'').replace(/<!--[^]*?-->/g,'').split('\n')
  .map(line=>line.trim()).filter(line=>line&&!/^!\[|^\x60{3}|^[:|]/.test(line)).slice(0,90)
  .map(line=>line.replace(/!?(?:\[([^\]]+)\]\([^)]*\))/g,'$1').replace(/<[^>]*>/g,'').replace(/[*_`]/g,'').trim()).filter(Boolean);
}
function qmRenderRelease(notes,available){
 const lines=qmReleaseLines(notes), d=qmU('qmReleaseNotes');
 qmU('qmReleaseTitle').textContent=available?qmCopy('Что нового в обновлении','What’s new in this update'):qmCopy('Что нового в этой версии','What’s new in this build');
 if(lines.length===0)lines.push(qmCopy('Автор релиза не добавил описание.','The release has no notes.'));
 d.replaceChildren();
 let list=null;
 for(const raw of lines){
   if(/^[-•]\s/.test(raw)){
     if(!list){list=document.createElement('ul');d.append(list);}
     const li=document.createElement('li');li.textContent=raw.replace(/^[-•]\s+/,'');list.append(li);continue;
   }
   list=null;
   const node=document.createElement(/^#{1,6}\s/.test(raw)?'h4':'p');
   node.textContent=raw.replace(/^#{1,6}\s+/,'');d.append(node);
 }
 const bullets=lines.filter(x=>/^[-•]\s/.test(x)).slice(0,2).map(x=>x.replace(/^[-•]\s+/,''));
 const summary=bullets.length?bullets.join(' · '):lines.filter(x=>!/^#/.test(x)).slice(0,1).join(' ');
 if(summary.trim())return summary.length>220?summary.slice(0,218)+'…':summary;
 return qmCopy('Открой описание релиза.','Open the release notes.');
}
function qmUpdatePaint(u){
 if(!u)return;
 const key=[u.phase,u.auto,u.current,u.next,u.notes,language].join('|');
 if(qmUpdateStatus===key)return;qmUpdateStatus=key;
 const available=!!u.next;
 const ready=available&&u.phase!=='checking'&&u.phase!=='installing';
 qmUpdateButton.hidden=qmUpdateSettings.hidden=false;
 qmUpdateButton.dataset.new=available?'true':'false';
 qmUpdateSettings.textContent=qmCopy('Обновления','Updates');
 qmUpdateButton.textContent=available?qmCopy('Есть обновление','Update available'):qmCopy('Обновления','Updates');
 qmU('qmUpdateTitle').textContent=qmCopy('Обновления QuietMix','QuietMix updates');
 qmU('qmUpdateVersion').textContent=qmCopy('Установлена версия: ','Installed version: ')+u.current;
 qmU('qmUpdateAutoLabel').textContent=qmCopy('Автоматически проверять обновления','Check for updates automatically');
 qmU('qmUpdateAuto').checked=!!u.auto;
 qmU('qmUpdateClose').textContent=qmCopy('Закрыть','Close');
 qmU('qmUpdateCheck').textContent=qmCopy('Проверить','Check now');
 qmU('qmUpdateInstall').textContent=qmCopy('Установить и перезапустить','Install and restart');
 qmU('qmUpdateDetails').textContent=qmCopy('Что нового','What’s new');
 qmU('qmUpdateDismiss').setAttribute('aria-label',qmCopy('Скрыть уведомление','Dismiss notification'));
 qmU('qmUpdateCheck').disabled=u.phase==='checking'||u.phase==='installing';
 qmU('qmUpdateInstall').hidden=!ready;
 const text={
  idle:()=>qmCopy('Проверяем только стабильные релизы GitHub.','Only stable GitHub releases are checked.'),
  checking:()=>qmCopy('Проверяю GitHub…','Checking GitHub…'),
  current:()=>qmCopy('Новых совместимых стабильных версий нет.','No newer compatible stable releases.'),
  available:()=>qmCopy('Доступна ','Available: ')+u.next+'. '+qmCopy('Микшер перезапустится только по твоей команде.','The mixer restarts only when you choose to install.'),
  installing:()=>qmCopy('Скачиваю и проверяю файлы. QuietMix пока продолжает работать.','Downloading and verifying. QuietMix is still running.'),
  error:()=>qmCopy('Не удалось проверить GitHub. Попробуй позже.','Could not check GitHub. Try again later.'),
  installError:()=>qmCopy('Не удалось подготовить обновление. Текущая версия не заменена.','Could not prepare the update. The current version was not replaced.')
 }[u.phase];
 qmU('qmUpdateInfo').textContent=text?text():'';
 const summary=qmRenderRelease(available?u.notes:qmCopy('- Обе темы и элементы управления переведены на Liquid Glass.\n- Настройки звука и лимиты приложений открываются внутри QuietMix.\n- Добавлены проверка обновлений и список изменений.\n- Выровнены ползунки, подписи и колонки списка приложений и полосы в стопке.','- Liquid Glass controls and both themes.\n- Sound settings and application limits open inside QuietMix.\n- Update checks and release notes.\n- Sliders, labels and source list columns and stacked controls stay aligned.'),available);
 if(available){
   qmU('qmUpdateHeadline').textContent=qmCopy('QuietMix ', 'QuietMix ')+u.next+' '+qmCopy('уже доступен','is available');
   qmU('qmUpdateSummary').textContent=summary;
 }
 if(u.phase==='available'&&available&&qmNotified!==u.next){
   qmNotified=u.next;
   if(!qmUpdateBox.open){qmUpdateNotice.classList.toggle('dark',state?.dark===true);qmUpdateNotice.hidden=false;}
 }
}
window.qmUpdatePaint=qmUpdatePaint;
window.qmOpenUpdates=qmShowUpdate;

window.qmUpdatePaint(state?.updater);
