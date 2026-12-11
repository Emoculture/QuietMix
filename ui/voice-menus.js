/* Keep the original selects as the audio bridge's source of truth. */
function qmInstallVoiceMenus(){
 if(typeof HTMLElement.prototype.showPopover!=="function")return;
 const app=document.getElementById("app"),optionsPanel=document.getElementById("voiceInputs");
 const menu=document.createElement("div");
 menu.id="qmVoiceMenu";menu.setAttribute("popover","auto");menu.setAttribute("role","listbox");
 document.body.append(menu);
 let active=null;
 const opened=()=>menu.matches(":popover-open");
 const choices=()=>Array.from(menu.querySelectorAll("button"));
 const close=(focus=false)=>{
  const previous=active;
  if(opened())menu.hidePopover();
  active=null;
  if(previous){previous.button.setAttribute("aria-expanded","false");if(focus)previous.button.focus();}
 };
 function position(){
  if(!active)return;
  const r=active.field.getBoundingClientRect(),width=Math.min(innerWidth-16,Math.max(r.width,active.select.id==="device"?270:164));
  const below=innerHeight-r.bottom-15,above=r.top-15,up=below<170&&above>below;
  menu.classList.toggle("rise",up);
  menu.style.width=width+"px";
  menu.style.left=Math.max(8,Math.min(r.left,innerWidth-width-8))+"px";
  menu.style.maxHeight=Math.max(65,Math.min(290,up?above:below))+"px";
  menu.style.top=up?"auto":(r.bottom+6)+"px";
  menu.style.bottom=up?(innerHeight-r.top+6)+"px":"auto";
 }
 function open(item){
  if(item.select.disabled||!item.select.options.length)return;
  if(active===item&&opened()){close(true);return;}
  if(opened())close();
  active=item;
  menu.classList.toggle("dark",app.classList.contains("dark"));
  menu.setAttribute("aria-label",item.select.getAttribute("aria-label"));
  menu.replaceChildren(...Array.from(item.select.options,opt=>{
   const b=document.createElement("button");b.type="button";b.setAttribute("role","option");b.setAttribute("aria-selected",String(opt.selected));b.textContent=opt.textContent;
   b.onclick=()=>{
    if(item.select.disabled||!Array.from(item.select.options).some(o=>o.value===opt.value)){close(true);return;}
    item.select.value=opt.value;close(true);
    item.select.dispatchEvent(new Event("change",{bubbles:true}));item.sync();
   };
   return b;
  }));
  position();
  menu.showPopover();item.button.setAttribute("aria-expanded","true");
  (menu.querySelector('[aria-selected="true"]')||choices()[0])?.focus();
 }
 for(const id of ["device","profile"]){
  const select=document.getElementById(id),field=select.closest(".voiceField");
  const button=document.createElement("button"),value=document.createElement("span");
  button.type="button";button.className="qm-voice-trigger";button.setAttribute("aria-haspopup","listbox");
  button.setAttribute("aria-controls",menu.id);button.setAttribute("aria-expanded","false");
  value.className="qm-voice-value";select.after(value);field.append(button);field.classList.add("qm-custom-picker");
  select.hidden=true;
  const item={select,field,button,sync(){
   const selected=select.selectedOptions[0]?.textContent||"—";
   if(value.textContent!==selected)value.textContent=selected;
   button.disabled=select.disabled||!select.options.length;
   button.setAttribute("aria-label",select.getAttribute("aria-label")+": "+selected);
   if(active===item&&(button.disabled||optionsPanel.hidden))close();
  }};
  button.onclick=()=>open(item);
  button.onkeydown=e=>{if(e.key==="ArrowDown"||e.key==="ArrowUp"){e.preventDefault();open(item);}};
  const observer=new MutationObserver(item.sync);
  observer.observe(select,{attributes:true,childList:true,subtree:true,characterData:true});
  // Audio updates can change selectedIndex without changing the markup.
  window.chrome?.webview?.addEventListener("message",item.sync);
  item.sync();
 }
 menu.addEventListener("toggle",()=>{if(!opened()&&active)close();});
 menu.addEventListener("keydown",e=>{
  if(e.key==="Escape"){e.preventDefault();close(true);return;}
  if(e.key==="Tab"){close(true);return;}
  const all=choices(),i=all.indexOf(document.activeElement);
  const next={ArrowDown:(i+1)%all.length,ArrowUp:(i+all.length-1)%all.length,Home:0,End:all.length-1}[e.key];
  if(next!==undefined){e.preventDefault();all[next]?.focus();}
 });
 addEventListener("resize",()=>{if(opened())position();});
 addEventListener("scroll",e=>{if(opened()&&e.target!==menu)position();},true);
}
qmInstallVoiceMenus();
