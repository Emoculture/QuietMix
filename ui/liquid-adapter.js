/* QuietMix adapter: native inputs and the WebView2 bridge own interaction.
   The upstream engine owns drawing and spring integration only. */
const qmSelector = '.top .segment,.pill,select,.volumeTile,.sourceBoard,.voiceDeckGlass,.voiceFootGlass,.matrix .card,.matrix .switch,.matrix .cardAction,.matrix .per,.presets button,#tourCard,#micCheckDialog,#qmSettingsDialog,#qmUpdateBox,[type=range]';
function qmInstallGlass() {
  const app = document.getElementById('app');
  const gpu = getGlassEngine();
  if (!gpu||matchMedia("(forced-colors: active)").matches) {document.documentElement.dataset.liquidRenderer="css";window.qmFallbackGlass?.();return;}
  const things = new Map(), css = new Map();
  let dead = false, frame = 0;
  const clamp01 = n=>Math.max(0,Math.min(1,n));
  const color = x=>{ if (!css.has(x)) css.set(x,gpu.resolveColor(x).slice(0,3)); return css.get(x); };
  const hostFor = el=> el.matches('input') ? el.parentElement : el.matches('select') ? el.closest('.voiceField') || el.parentElement : el;
  let hover = null;
  let held = null;
  const ro = new ResizeObserver(()=>queue());
  const io = new IntersectionObserver(entries=>{
    for(const entry of entries) for(const b of things.values()) if(b.host===entry.target){b.onScreen=entry.isIntersecting;update(b);}
  });
  const appearance = ()=>app.classList.contains('dark');
  function add(el) {
    const host=hostFor(el);
    if(!host||Array.from(things.values()).some(b=>b.host===host))return;
    const cvs=document.createElement('canvas'), ctx=cvs.getContext('2d');
    if(!ctx)return;
    const variant=el.matches('.segment')?'tabs':el.matches('input')?'range':el.matches('.switch')?'switch':el.matches('.volumeTile,.sourceBoard,.voiceDeckGlass,.voiceFootGlass,.matrix .card,#tourCard,#micCheckDialog,#qmSettingsDialog,#qmUpdateBox')?'panel':'button';
    const b={el,host,cvs,variant,w:0,h:0,r:0,x:0,y:0,dark:false,onScreen:true,key:'',value:{x:0,v:0},press:{x:0,v:0},target:0,tabData:[],active:false};
    const view={canvas:cvs,ctx,visible:false,dirty:true,button:false,step(dt,still){
      if(still) { b.press.x=0; b.value.x=b.target; b.press.v=b.value.v=0; return false; }
      const a=stepSpring(b.press,held===el&&!el.disabled?1:hover===el&&!el.disabled ? .18 : 0,{omega:23,zeta:.80},dt);
      const c=stepSpring(b.value,b.target,{omega:variant==='tabs'?10:22,zeta:.88},dt);
      return a||c;
    },lens(){
      if(!b.active||b.w<2||b.h<2)return null;
      const {w,h,dark}=b, p=clamp01(b.press.x), base=color(dark?'#181c29':'#e9edf7'), accent=color(dark?'#399efa':'#1f71e6');
      const tint=color(el.id==='primary'?(dark?'#2256ae':'#a6cfff'):dark?'#2a3344':'#f1f5ff');
      let hx=w/2-1, hy=h/2-1, cx=w/2, cy=h/2, rad=b.r, paint=null;
      let optical=.38, bevel=36, strength=.69;
      if(variant==='tabs'){
        const first=b.tabData[0],last=b.tabData.at(-1),v=clamp01(b.value.x);
        if(!first||!last)return null;
        cx=first.x+(last.x-first.x)*v;cy=h/2;
        hx=(first.w+(last.w-first.w)*v)/2-1;hy=Math.min(first.h,h-6)/2;rad=hy;
        const motion=Math.min(1,Math.abs(b.target-b.value.x)*4);hy+=motion*1.6;hx+=motion*3;
        optical=.62+p*.25;
        paint=back=> {
          back.fillStyle=dark?'#141925':'#dfe8f7';back.fillRect(0,0,w,h);
          for(const q of b.tabData){
            if(q.visuals) continue;
            back.fillStyle=dark?'#dce9ff':'#253859';back.globalAlpha=.45;
            back.font=q.font;back.textAlign='center';back.textBaseline='middle';back.fillText(q.label,q.x,cy);back.globalAlpha=1;
          }
        };
      } else if(variant==='range'||variant==='switch'){
        const v=clamp01(b.value.x),vertical=b.vertical;
        if(variant==='switch'){hx=hy=Math.min(9,h*.31)+p;cx=4+hy+v*Math.max(0,w-8-2*hy);}
        else if(vertical){hx=w*.38+p*4;hy=5+p*4;cy=Math.max(9,Math.min(h-9,(1-v)*h));}
        else {hx=9+p*4;hy=Math.min(h*.38,9+p*3);cx=9+v*Math.max(0,w-18);}
        rad=Math.min(hx,hy);
        optical=.82+p*.16;
        paint=back=>{
          back.fillStyle=dark?'#222b3b':'#dce6f6';back.fillRect(0,0,w,h);
          back.fillStyle=dark?'#3ba9ff':'#1774db';
          if(vertical){back.fillRect(0,cy,w,h-cy);back.fillStyle='#beefff';back.fillRect(0,cy,w,1);}
          else if(variant==='range'){back.fillRect(0,h/2-2,cx,4);back.fillStyle=dark?'#546480':'#a8bcd5';back.fillRect(cx,h/2-2,w-cx,4);}
          else {back.globalAlpha=v*.8;back.fillRect(0,0,w,h);back.globalAlpha=1;}
        };
      } else if(variant==='panel'){
        optical=.26;bevel=28;strength=.55;
        paint=back=>{
          const g=back.createLinearGradient(0,0,w,h);
          g.addColorStop(0,dark?'#252d42':'#fbfdff');g.addColorStop(.58,dark?'#101521':'#e8effb');g.addColorStop(1,dark?'#20283a':'#dce7f7');
          back.fillStyle=g;back.fillRect(0,0,w,h);
          const light=back.createRadialGradient(w*.23,0,0,w*.23,0,Math.max(5,w*.72));
          light.addColorStop(0,dark?'rgba(75,125,218,0.28)':'rgba(148,185,255,0.28)');
          light.addColorStop(1,'rgba(120,155,240,0)');
          back.fillStyle=light;back.fillRect(0,0,w,h);
        };
      } else {
        hx-=p*1.4;hy-=p*.9;
        paint=back=>{
          const g=back.createLinearGradient(0,0,w,h);
          g.addColorStop(0, dark?'#37475f':'#fafcff');
          g.addColorStop(1, el.id==='primary'?(dark?'#2455a3':'#9fc6ff'):(dark?'#182131':'#dce7f8'));
          back.fillStyle=g;back.fillRect(0,0,w,h);
        };
      }
      const unit= Math.min(1, Math.max(.12,hy/31));
      return {left:0,top:0,width:w,height:h,unit,cx,cy,hx:Math.max(1,hx),hy:Math.max(1,hy),radius:rad,bodyX:0,bevel,shadow:.08,shadowSoftness:18,shadowOffset:10,strength,color:variant==='range'||variant==='switch'?accent:tint,surface:base,edgeClear:0,border:color(dark?'#e1efff':'#fff'),borderAlpha:dark?.42:.82,refraction:{paint,refract:13+19*p,magnify:optical*.13,dispersion:.13*optical,blurCenter:variant==='panel'?4:.25,blurEdge:variant==='panel'?7:1.75,frost:variant==='panel'?.39:.18},cursorLight:variant!=='panel',pointerLight:variant!=='panel',screenX:b.x+cx,screenY:b.y+cy};
    },drawn(){host.classList.add('lgm-ready');},lost(){
      dead=true; for(const q of things.values())q.host.classList.remove('lgm-ready');
      document.documentElement.dataset.liquidRenderer="css";window.qmFallbackGlass?.();
    }};
    b.view=view;
    cvs.className='lgm-canvas lgm-'+variant;cvs.setAttribute('aria-hidden','true');
    cvs.dataset.glassSkip='';
    host.classList.add('lgm-host','lgm-host-'+variant);
    host.prepend(cvs);things.set(el,b);ro.observe(host);io.observe(host);gpu.add(view);update(b,true);
  }
  function update(b,first=false){
    if(dead)return;
    const {el,host,view}=b, box=host.getBoundingClientRect();
    const hidden=!!el.closest('[hidden],[inert]')||!b.onScreen||!box.width||!box.height||app.classList.contains('flat');
    if(hidden){
      if(b.active){ b.active=false;view.visible=false;host.classList.remove('lgm-ready');gpu.wake(); }
      return;
    }
    const was=b.active;
    if(b.cvs.parentNode!==host){host.classList.remove('lgm-ready');host.prepend(b.cvs);view.dirty=true;gpu.wake();}
    b.active=true;view.visible=true;
    b.w=host.clientWidth;b.h=host.clientHeight;b.x=box.x;b.y=box.y;b.dark=appearance();
    b.r=parseFloat(getComputedStyle(host).borderTopLeftRadius)||Math.min(b.h/2,17);
    b.vertical=host.classList.contains('volPillar');
    if(b.variant==='tabs'){
      b.tabData=Array.from(host.querySelectorAll('button[data-mode]')).map(q=>({x:q.offsetLeft+q.offsetWidth/2,w:q.offsetWidth,h:q.offsetHeight,font:getComputedStyle(q).font,label:q.textContent,visuals:q===document.activeElement}));
      b.target=host.querySelector('[data-mode=voice]').getAttribute('aria-pressed')==='true'?1:0;
    } else if(b.variant==='range') b.target=(Number(el.value)-Number(el.min))/(Number(el.max)-Number(el.min));
    else if(b.variant==='switch')b.target=(el.checked||el.getAttribute('aria-checked')==='true')?1:0;
    if(first||!was){b.value.x=b.target;b.value.v=0;}
    const key=[b.w,b.h,b.r,b.dark,b.target,b.tabData.map(q=>q.label).join('|'),el.id==='primary'&&el.textContent].join('/');
    if(!was||key!==b.key){view.dirty=true;b.key=key;gpu.wake();}
  }
  function scan(){
    frame=0;if(dead)return;
    for(const [el,b] of things)if(!el.isConnected||!b.host.contains(el)){gpu.remove(b.view);ro.unobserve(b.host);io.unobserve(b.host);b.cvs.remove();b.host.classList.remove('lgm-ready','lgm-host','lgm-host-'+b.variant);things.delete(el);}
    for(const el of document.querySelectorAll(qmSelector))if(!things.has(el))add(el);
    for(const b of things.values())update(b);
    document.documentElement.dataset.liquidRenderer='webgl2';
  }
  function queue(){if(!frame&&!dead)frame=requestAnimationFrame(scan);}
  function pointer(e,down){
    const target=e.target instanceof Element?e.target.closest(qmSelector):null;
    const el=target&&things.has(target)?target:target?.closest('.segment');
    if(down){held=el;if(things.has(el)&&!el.disabled)gpu.light(things.get(el).view,{on:el,press:true});}
    else if(hover!==el){hover=el;} else return;
    gpu.wake();
  }
  document.addEventListener('pointerover',e=>pointer(e,false),{passive:true});
  document.addEventListener('pointerdown',e=>pointer(e,true),{passive:true});
  for(const name of ['pointerup','pointercancel'])window.addEventListener(name,()=>{held=null;gpu.wake();},{passive:true});
  document.addEventListener('quietmix-optics',queue);
  document.addEventListener('input',queue,{passive:true});
  document.addEventListener('change',queue,{passive:true});
  document.addEventListener('scroll',queue,{passive:true,capture:true});
  const obs = new MutationObserver(list=>{
    if(list.some(x=>x.type==='childList'&&([...x.addedNodes,...x.removedNodes].some(n=>n instanceof Element&&!n.matches('.lgm-canvas')) || x.target.matches?.('button[data-mode],#primary,#peakToggle')) ||
      x.type==='attributes'&&x.target.matches?.(qmSelector+',#app,.deckFold,.advFold,#micCheckDialog,#tourDialog,#qmSettingsDialog,#qmUpdateBox')))queue();
  });
  obs.observe(document.body,{subtree:true,childList:true,attributes:true,attributeFilter:['aria-checked','aria-pressed','hidden','inert','open','class','disabled']});
  queue();
}
qmInstallGlass();
