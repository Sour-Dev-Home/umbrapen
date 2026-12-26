{
const $=id=>document.getElementById(id);

// ---------- which half comes first ----------
// Nothing is sent anywhere. The browser is only asked what it runs on, to put that half first.
const device=()=>{const u=navigator.userAgent;
  // An iPad calls itself a Mac, but a Mac has no touch screen.
  if(/iPad/.test(u)||/Macintosh/.test(u)&&navigator.maxTouchPoints>1)return'ipad';
  if(/iPhone|iPod|Android|Mobile/.test(u))return'phone';
  if(/Windows NT/.test(u))return'pc';
  return/Macintosh/.test(u)?'mac':'other'};
{const d=device(),known=d==='pc'||d==='ipad',halves=$('halves'),half=n=>halves.querySelector(`[data-for=${n}]`);
  if(d==='ipad')halves.prepend(half('ipad'));
  if(known)half(d).classList.add('here');
  $('get').classList.add(known?'known':'lacking')}

// ---------- the drawing ----------
// Strokes of [x, y, width], all from 0 to 1 on the iPad. The PC shows the iPad's shape in its middle.
const pad=$('pad'),pc=$('pc'),pencil=$('pencil'),calm=matchMedia('(prefers-reduced-motion: reduce)');
const curve=(p,a,b,n=40)=>Array.from({length:n+1},(_,i)=>{const t=i/n,u=1-t,at=k=>u*u*u*p[k]+3*u*u*t*p[k+2]+3*u*t*t*p[k+4]+t*t*t*p[k+6];
  return[at(0),at(1),a+(b-a)*Math.sin(t*Math.PI)]});
const twig=()=>{const s=[curve([.5,.93,.47,.7,.56,.45,.52,.12],.005,.014)];
  for(const[y,w]of[[.39,.19],[.56,.25],[.74,.27]])for(const d of[-1,1]){const x=.51,l=[x+d*w,y-.17];
    s.push(curve([x,y,x+d*w*.2,y-.2,x+d*w*.7,y-.24,...l],.003,.02),curve([...l,x+d*w*.85,y-.02,x+d*w*.4,y+.03,x,y],.003,.011))}
  s.at(-1).reverse(); // so that it ends at a leaf's tip, and the pencil stands there
  return s};
const sea=()=>{const s=[Array.from({length:121},(_,i)=>{const t=i/120,a=t*Math.PI*6,r=.02+t*.13;return[.6+Math.cos(a)*r*.75,.3+Math.sin(a)*r,.005+.016*t]})];
  for(const[y,x,w]of[[.62,.12,.022],[.74,.2,.028],[.86,.1,.034]])s.push(Array.from({length:101},(_,i)=>{const t=i/100;
    return[x+t*.7,y+Math.sin(t*Math.PI*6)*.032,.004+w*(.5-.5*Math.cos(t*Math.PI*6))]}));
  return s};
let strokes=twig(),now=null,touched=false,frame=0,next=0;
const paint=(c,colour,fit)=>{const g=c.getContext('2d'),H=c.height,W=fit?H*4/3:c.width,X=(c.width-W)/2;g.clearRect(0,0,c.width,H);g.strokeStyle=colour;g.lineCap='round';
  for(const s of strokes)for(let i=0;i<s.length;i++){const a=s[Math.max(0,i-1)],b=s[i];g.lineWidth=Math.max(1,b[2]*H);
    g.beginPath();g.moveTo(X+a[0]*W,a[1]*H);g.lineTo(X+b[0]*W+.01,b[1]*H);g.stroke()}};
// The pencil stands on its shadow, where the line ends.
const stand=()=>{const d=$('desk').getBoundingClientRect(),r=pad.getBoundingClientRect(),p=strokes.at(-1)?.at(-1)||[.5,.6];
  const k=Math.max(.75,Math.min(1.25,r.width/300));
  pencil.firstElementChild.setAttribute('transform',`translate(${r.left-d.left+p[0]*r.width} ${r.top-d.top+p[1]*r.height}) scale(${k})`)};
const all=()=>{paint(pad,'#e79ac8');paint(pc,'#8c2f6b',true);stand()};
const fit=()=>{for(const c of[pad,pc]){const r=c.getBoundingClientRect();if(!r.width)return;c.width=r.width*devicePixelRatio;c.height=r.height*devicePixelRatio}all()};
const stop=()=>{cancelAnimationFrame(frame);frame=0};
const point=e=>{const r=pad.getBoundingClientRect(),x=(e.clientX-r.left)/r.width,y=(e.clientY-r.top)/r.height,last=now.at(-1);
  const w=e.pointerType==='pen'&&e.pressure?.003+e.pressure*.035:last?last[2]*.8+.2*Math.max(.005,.032-Math.hypot(x-last[0],y-last[1])*.5):.012;
  now.push([Math.max(0,Math.min(1,x)),Math.max(0,Math.min(1,y)),w])};
pad.addEventListener('pointerdown',e=>{if(now||e.button)return;stop();pad.setPointerCapture(e.pointerId);if(!touched){strokes=[];touched=true}now=[];now.id=e.pointerId;strokes.push(now);point(e);all()});
pad.addEventListener('pointermove',e=>{if(now?.id!==e.pointerId)return;const many=e.getCoalescedEvents?.()||[];for(const p of many.length?many:[e])point(p);all()});
for(const n of['pointerup','pointercancel'])pad.addEventListener(n,e=>{if(now?.id===e.pointerId)now=null});
$('clear').addEventListener('click',()=>{stop();strokes=[];touched=true;now=null;all();$('said').textContent='Cleared'});
// For the keyboard, and for everyone who would rather watch: about two and a half seconds, then it's still.
$('auto').addEventListener('click',()=>{stop();now=null;touched=false;const[name,make]=[['the sun over the sea',sea],['a twig with leaves',twig]][next++%2],whole=make();
  const end=()=>{frame=0;strokes=whole;all();$('said').textContent=`Drawn: ${name}`};
  if(calm.matches)return end();
  const count=whole.reduce((n,s)=>n+s.length,0),start=performance.now();
  const step=t=>{let left=Math.ceil(count*Math.max(0,t-start)/2500);if(left>=count)return end();
    strokes=[];for(const s of whole){if(left<=0)break;strokes.push(s.slice(0,left));left-=s.length}
    all();frame=requestAnimationFrame(step)};
  frame=requestAnimationFrame(step)});
new ResizeObserver(fit).observe($('desk'));fit();
}
