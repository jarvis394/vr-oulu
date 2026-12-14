// Run from the project root with node Blender/crew-atlas.mjs and librsvg installed.
import {writeFileSync,unlinkSync} from "node:fs"
import {execFileSync} from 'node:child_process'
let svg='<svg xmlns="http://www.w3.org/2000/svg" width="2048" height="2048" font-family="DejaVu Sans" font-weight="bold">'
function rect(x,y,w,h,c,r=0){svg+='<rect x="'+x+'" y="'+y+'" width="'+w+'" height="'+h+'" rx="'+r+'" fill="'+c+'"/>'}
function label(x,y,size,t,c='#fff'){svg+='<text x="'+x+'" y="'+y+'" fill="'+c+'" font-size="'+size+'">'+t+'</text>'}
function path(d,c,w=0){svg+='<path d="'+d+'" '+(w?'stroke="'+c+'" stroke-width="'+w+'" fill="none"':'fill="'+c+'"')+'/>'}
let seed=924
const random=()=>((seed=seed*16807%2147483647)/2147483647)
const colors=['#222c38','#546172','#c8cdd0','#e8e4d8','#f4ac24','#e55832','#1976ae','#4b3935','#075897','#d6d4cc','#092039','#f3eee1','#102337','#131c26','#e1e6e9','#18ecdc']
for(let i=0;i<16;i++){
 svg+='<g transform="translate('+512*(i%4)+' '+512*Math.floor(i/4)+')">'
 rect(0,0,512,512,colors[i])
 if(i===8){
  // Embroidered continents on the globe.
  for(const d of ['M23 119L79 59 147 74 119 105 165 114 142 154 115 165 100 209 83 200 59 143Z','M117 212L157 222 187 268 159 323 148 402 131 375 132 320 112 277Z','M174 51L213 42 204 107 181 121Z','M235 178L281 168 302 215 322 230 289 305 269 330 253 279 251 245 226 231Z','M236 158L252 103 279 114 316 73 411 74 488 107 437 141 410 189 377 225 357 201 334 238 317 182 276 146Z','M404 307L437 273 460 323 449 355 399 339Z','M6 469L98 453 144 469 233 438 391 465 506 452 506 506 6 506Z'])path(d,'#7cce91')
  for(let k=0;k<23;k++){let x=15+random()*430,y=80+random()*345;path('M'+x+' '+y+'q25 -17 52 -7q-20 -2 -52 7','#d7eff3')}
  for(let x=10;x<510;x+=82)for(let y=10;y<500;y+=13)rect(x,y,1.8,7,'#f1e7bb')
 }
 if(i===9)for(let k=0;k<95;k++){let x=random()*510,y=random()*505;path('M'+x+' '+y+'l'+(random()*70-35)+' -48 l5 10Z',k%2?'#b3b0aa':'#f5f2ea')}
 if(i===10){
  rect(13,15,486,482,'#0c2940',9);label(32,64,33,'ORBIT   /   07','#89ffff')
  for(let i=0;i<13;i++)path('M36 '+(90+20*i)+'h440','#28516a',2)
  for(let i=0;i<22;i++)path('M'+(36+i*21)+' 90v240','#28516a',2)
  for(let i=0;i<2;i++)path(Array.from({length:220},(_,k)=>(k?'L':'M')+(36+k*2)+' '+(210+98*Math.cos(k*.034+i*.68))).join(''),i?'#fb9642':'#33efef',6)
  label(32,413,58,'408','#fff');label(168,413,26,'KM','#91cddd');label(279,413,54,'7.66','#fff');label(416,413,22,'KM/S','#91cddd')
  for(let j=0;j<20;j++)rect(36+22*j,450,17,17,j<17?'#48e2c7':'#326681')
 }
 if(i===11){
  rect(0,0,512,130,'#e95823');label(33,90,64,'ORANGE');label(32,212,51,'DRINK  04','#1a2a3a');rect(32,240,450,8,'#ea571d')
  label(36,305,34,'REHYDRATE','#263346');label(36,350,28,'240 mL   /   COLD','#263346')
  for(let j=0;j<100;j++)rect(38+4.3*j,395,random()*4,69,'#1d2830')
 }
 if(i===12){
  svg+='<radialGradient id="glass"><stop stop-color="#08111c"/><stop offset=".46" stop-color="#332359"/><stop offset=".7" stop-color="#157584"/><stop offset="1" stop-color="#030812"/></radialGradient><circle cx="256" cy="256" r="248" fill="url(#glass)"/><circle cx="194" cy="136" r="37" fill="#accfff" opacity=".55"/>'
 }
 if(i===13){label(18,210,128,'EVA');label(22,390,116,'07','#ffc437')}
 if(i===14){label(20,224,124,'ISS','#223648');rect(18,278,475,66,'#da512a');label(24,442,74,'CREW','#223648')}
 if(i===0||i===7||i===8)for(let y=0;y<512;y+=6)path('M0 '+y+'h512','#00000030',2)
 if(i===7||i===8)for(let x=0;x<512;x+=5)path('M'+x+' 0v512','#ffffff28',2)
 if(i===1||i===2||i===9)for(let j=0;j<100;j++)rect(random()*240,random()*510,random()*270,1,random()>.5?'#ffffff30':'#00000023')
 for(let j=0;j<170;j++)rect(random()*509,random()*509,2,2,random()>.5?'#ffffff28':'#00000026')
 svg+='</g>'
}
writeFileSync('Blender/crew.svg',svg+'</svg>')
execFileSync('rsvg-convert',['Blender/crew.svg','-o','Assets/Spacewalk/Textures/T_CrewEquipment.png'])
unlinkSync('Blender/crew.svg')
