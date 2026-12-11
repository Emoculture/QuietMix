/* Local HTML dialogs for settings formerly opened in WinForms by the web UI. */
const qmCopy=(ru,en)=>language==='en'?en:ru;
const qmDialog=document.createElement('dialog');
qmDialog.id='qmSettingsDialog';
qmDialog.setAttribute('aria-labelledby','qmSettingsTitle');
qmDialog.innerHTML='<form class="qm-modal-form"><h2 id="qmSettingsTitle"></h2><p class="qm-modal-kicker">QUIETMIX</p><div class="qm-fields"></div><p class="qm-settings-message" role="status"></p><footer class="qm-modal-actions"><button class="pill qm-modal-cancel" type="button"></button><button class="pill primary qm-modal-save" type="submit"></button></footer></form>';
document.body.append(qmDialog);
const qmForm=qmDialog.querySelector('form'), qmFields=qmDialog.querySelector('.qm-fields'), qmMessage=qmDialog.querySelector('.qm-settings-message'),qmSave=qmDialog.querySelector('.qm-modal-save');
const qmCancel=qmDialog.querySelector('.qm-modal-cancel');
let qmSubmit=null, qmReturnFocus=null, qmSavingTimer=0;
qmCancel.onclick=()=>qmDialog.close();
qmDialog.onclose=()=>{clearTimeout(qmSavingTimer);qmSubmit=null;if(qmReturnFocus?.isConnected)qmReturnFocus.focus();qmReturnFocus=null;};
qmForm.onsubmit=e=>{e.preventDefault();qmSubmit?.();};
function qmOpen(title,fields,save){
  if(qmDialog.open)return;
  qmReturnFocus=document.activeElement;
  qmDialog.classList.toggle('dark',state.dark);
  qmDialog.querySelector('h2').textContent=title;
  qmCancel.textContent=qmCopy('Отмена','Cancel');
  qmSave.textContent=qmCopy('Сохранить','Save');
  qmSave.disabled=false;
  qmMessage.textContent='';qmFields.replaceChildren(...fields);qmSubmit=save;
  qmDialog.showModal();
}
function qmField(title,ctl){
 const row=document.createElement('label');
 row.className='qm-field';
 const text=document.createElement('span');text.textContent=title;row.append(text,ctl);return row;
}
function qmCheckbox(checked){
 const input=document.createElement('input');input.type='checkbox';input.checked=checked;return input;
}
function qmSelect(items,value){
 const sel=document.createElement('select');
 for(const [key,name] of items)sel.add(new Option(name,key));
 sel.value=value;return sel;
}
function qmOpenRule(key){
 const item=state?.apps.find(x=>x.id===key);
 if(!item||item.excluded)return;
 const mode=state.mode, isCap=mode==='cap';
 const own=qmCheckbox(item.custom??item.rule>=0);
 const range=document.createElement('input');range.type='range';range.min='0';range.max='100';
 range.value=own.checked?item.rule:state.value;range.disabled=!own.checked;
 const out=document.createElement('output');
 const box=document.createElement('span');box.className='qm-range-field';
 const shell=document.createElement('span');shell.className='lgm-range-wrap';shell.append(range);box.append(shell,out);
 const refresh=()=>{out.textContent=range.value+'%';out.value=out.textContent;};
 range.oninput=refresh; refresh();
 own.onchange=()=>{range.disabled=!own.checked;if(!own.checked)range.value=state.value;refresh();};
 qmOpen(item.name,[qmField(qmCopy('Использовать отдельное значение','Use a custom value'),own),qmField(isCap?qmCopy('Лимит громкости','Volume cap'):qmCopy('Приглушение','Ducking'),box)],()=>{
   post('ruleSave',{key,mode,value:Number(range.value),custom:own.checked?1:0});
   qmDialog.close();
 });
}
function qmOpenBehavior(){
 const b=state?.behavior;
 if(!b||state.mode!=='voice')return;
 const filter=qmCheckbox(b.filter);
 const recovery=qmSelect([[0,qmCopy('Быстро','Fast')],[1,qmCopy('Плавно','Smooth')]],b.smooth?1:0);
 const mods=qmSelect([[0,'Ctrl + Alt'],[1,'Ctrl + Shift'],[2,'Alt + Shift'],[3,'Ctrl + Alt + Shift']],b.mods);
 const key=qmSelect(b.keys.map(k=>[k.value,k.label]),b.key);
 qmOpen(qmCopy('Речь и управление','Speech and controls'),[
   qmField(qmCopy('Фильтр речи','Speech filter'),filter),qmField(qmCopy('Возврат громкости','Volume recovery'),recovery),
   qmField(qmCopy('Модификаторы','Modifiers'),mods),qmField(qmCopy('Клавиша паузы','Pause key'),key),updates
 ],()=>{
   qmSave.disabled=true;
   clearTimeout(qmSavingTimer);
   qmSavingTimer=setTimeout(()=>qmBehaviorResult(false,true),4000);
   post('behaviorSave',{filter:filter.checked?1:0,smooth:Number(recovery.value),mods:Number(mods.value),hotkey:Number(key.value)});
 });
}
function qmBehaviorResult(ok,timeout=false){
 clearTimeout(qmSavingTimer);
 if(!qmDialog.open||!qmSave.disabled)return;
 qmSave.disabled=false;
 if(ok)qmDialog.close();
 else qmMessage.textContent=timeout?qmCopy('Не удалось сохранить настройки.','Could not save your settings.'):qmCopy('Сочетание занято. Прежнее не изменено.','Shortcut is in use. The previous shortcut was kept.');
}

window.qmOpenRule=qmOpenRule;window.qmOpenBehavior=qmOpenBehavior;window.qmBehaviorResult=qmBehaviorResult;
