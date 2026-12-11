(() => {
  const mock=new EventTarget();
  const apps=[['chrome','Google Chrome',46,65,true,false,false,true],['music','Spotify',64,65,true,false,false,false],['discord','Discord',35,85,false,true,false,false],['edge','Microsoft Edge',27,40,true,false,true,false],['vlc','VLC',55,65,true,false,false,false],['steam','Steam',22,40,true,false,false,false],['firefox','Firefox',46,50,true,false,false,false],['notepad','Блокнот',73,85,false,false,true,false],['telegram','Telegram',32,65,false,false,false,true],['player','Медиаплеер',20,100,true,false,false,false]];
  const state={mode:'cap',language:'ru',tourSeen:true,peakGuard:true,value:65,threshold:-38,meter:64,talking:false,running:true,readout:'−23',calInfo:'Порог настроен: −38 дБ',status:'Автолимит включён. Микрофон не используется.',action:'Пауза',shortcut:'Ctrl + Alt + F9 · Пауза / Продолжить',devices:['Микрофон Windows','USB Microphone'],device:0,profile:1,glass:true,glow:true,grid:true,pet:true,ring:0,dark:true,logo:window.__qmDemoIcon,apps:apps.slice(0,4).map(record)};
  function record([id,name,volume,rule,on,pinned,excluded,peak]){return {id,name,volume,rule,on,pinned,excluded,peak,icon:''};}
  const q=new URLSearchParams(location.search);
  if(q.has('voice')){state.mode='voice';state.value=75;state.talking=true;}
  if(q.has('many'))state.apps=apps.map(record);
  if(q.has('light'))state.dark=false;
  if(q.has('en'))state.language='en';
  state.updater={phase:"idle",current:"1.0.2-preview.3",next:"",notes:"",auto:true};
  state.behavior={filter:true,smooth:false,mods:0,key:120,keys:[{value:120,label:"F9"},{value:121,label:"F10"}]};
  function publish(){
    state.status=state.mode==="voice"?"Голос активен. Выбранные приложения приглушены.":"Автолимит включён. Микрофон не используется.";
    state.colors=state.dark?{bg:'#07090d',panel:'#181d27',ink:'#ebf2ff',mute:'#a3b3cc',accent:'#55abff',line:'#38455b',soft:'#26364f',onAccent:'#071021',success:'#53dba5'}:{bg:'#e8edf7',panel:'#f9fbff',ink:'#17223b',mute:'#506586',accent:'#1975ed',line:'#c2d0e8',soft:'#e3ecff',onAccent:'#fff',success:'#128467'};
    mock.dispatchEvent(new MessageEvent('message',{data:structuredClone(state)}));
  }
  window.__qmMessages=[];
  mock.postMessage=(data)=>{
    data=typeof data==='string'?JSON.parse(data):data;
    window.__qmMessages.push(data);
    let cmd=data.cmd, a=state.apps.find(a=>a.id===data.key);
    if(cmd==='painted'){mock.dispatchEvent(new MessageEvent('message',{data:{startup:true}}));return;}
    if(cmd==='updateCheck'){
      state.updater.phase='checking';
      setTimeout(()=>{state.updater.phase='available';state.updater.next='1.0.3';state.updater.notes='## Что нового\n- Плавное переключение между режимами.\n- Настройки громкости для каждого приложения.\n- Улучшен вид чёрной темы.';publish();},400);
    }
    if(cmd==='updateAuto')state.updater.auto=data.value===1;
    if(cmd==='updateInstall')state.updater.phase='installing';
    if(cmd==='theme')state.dark=!state.dark;
    if(cmd==='language')state.language=data.value;
    if(cmd==='mode'){state.mode=data.value;state.talking=state.mode==='voice';}
    if(cmd==='toggle'){state.running=!state.running;state.action=state.running?'Пауза':'Включить';}
    if(cmd==='amount')state.value=data.value;
    if(cmd==='threshold')state.threshold=data.value;
    if(cmd==='device')state.device=data.value;
    if(cmd==='profile')state.profile=data.value;
    if(cmd==='peak')state.peakGuard=!state.peakGuard;
    if(cmd==='exclude'&&a)a.excluded=!a.excluded;
    if(cmd==='pin'&&a)a.pinned=!a.pinned;
    if(cmd==='ruleSave'&&a){a.rule=data.value;a.custom=!!data.custom;}
    if(cmd==='behaviorSave'){mock.dispatchEvent(new MessageEvent('message',{data:{behaviorSaved:true}}));}
    if(cmd==='route'&&a)a.on=!a.on;
    if(cmd==='peakApp'&&a)a.peak=!a.peak;
    if(cmd==='scan')state.apps=apps.map(record);
    requestAnimationFrame(publish);
  };
  if(new URLSearchParams(location.search).has('update-demo'))setTimeout(()=>{
    state.updater.phase='available';state.updater.next='1.0.3';
    state.updater.notes='## Что нового\n- Плавное переключение между режимами.\n- Настройки громкости для каждого приложения.\n- Улучшен вид чёрной темы.';
    publish();
  },1200);
  window.chrome ||= {};
  window.chrome.webview=mock;
})();
