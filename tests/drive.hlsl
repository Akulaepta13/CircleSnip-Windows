cbuffer Frame {float t; float blueTag; float scale; float frame;};
float4 vs(uint id:SV_VertexID):SV_Position {
  float2 p=float2((id<<1)&2,id&2);
  return float4(p*float2(2,-2)+float2(-1,1),0,1);
}
float hash(float2 p){return frac(54.0*frac(dot(p,float2(.06711056,.00583715))));}
float2 city(float3 p){
  float2 id=floor(p.xz/5.0);
  float2 cc=abs(p.xz-id*5-2.5);
  float height=3+hash(id)*19;
  float3 d=float3(cc.x-1.93,p.y-height,cc.y-2.12);
  float building=max(max(d.x,d.y),d.z);
  if(abs(id.x+.5)<1.1) building=abs(p.x)<4?4-abs(p.x):1;
  return float2(min(p.y,building),building<p.y?1:0);
}
float3 trace(float3 ro,float3 rd){
  float dist=.05;
  float2 cell=0;
  float3 pos=ro;
  [loop] for(int i=0;i<52;i++){
    pos=ro+rd*dist;
    cell=city(pos);
    if(cell.x<.014+.0006*dist||dist>100)break;
    dist+=max(.012,cell.x*.91);
  }
  float3 sky=lerp(float3(1.0,.56,.31),float3(.04,.075,.25),smoothstep(-.16,.58,rd.y));
  float sun=length(rd.xy-float2(.035,.096));
  sky+=float3(.95,.57,.19)*exp(-sun*12.0)+float3(1,.81,.48)*(1-smoothstep(.044,.046,sun));
  if(dist>100 || cell.x>.1)return sky;
  float3 col;
  if(cell.y>.5){
    float2 id=floor(pos.xz/5);
    float2 side=abs(frac(pos.xz/5)-.5);
    float u=side.x>side.y?pos.z:pos.x;
    float2 uv=float2(u*1.6,pos.y*1.03);
    float2 f=frac(uv);
    float cn=hash(floor(uv)+id*2);
    float light=step(.40,cn)*step(.15,f.x)*step(.22,f.y)*step(f.y,.8);
    col=lerp(float3(.046,.08,.17),float3(.11,.14,.25),hash(id));
    col+=light*lerp(float3(.99,.68,.24),float3(.14,.72,.99),step(.5,hash(id)))*(.3+.65*cn);
    col+=float3(.68,.18,.17)*pow(abs(rd.z),6.0)*.32;
  }else{
    float xx=abs(pos.x);
    float lane=abs(xx-1.35);
    float edge=abs(xx-4.35);
    float road=step(.065,frac(pos.z*.53));
    col=float3(.08,.09,.15)+.05*road+.065*hash(floor(pos.xz*3));
    col+=float3(.8,.87,1)*exp(-lane*32)*step(.45,frac(pos.z*.13));
    col+=float3(.12,.8,1)*exp(-edge*12);
    col+=float3(.96,.32,.18)*exp(-abs(xx-3.58)*4)*(.6+.4*sin(pos.z*.53));
  }
  return lerp(col,sky,1-exp(-dist*.016));
}
float4 ps(float4 p:SV_Position):SV_Target {
  if(all(abs(p.xy-float2(110,192))<22))return float4(frac(frame*.037),frac(frame*.017),.988,1);
  if(all(abs(p.xy-float2(960,540))<float2(20,15)) || all(abs(p.xy-float2(990,69))<4) || all(abs(p.xy-float2(960,1076))<4))return float4(223,53,129,255)/255;
  if(all(abs(p.xy-float2(730,320))<10))return float4(.95,.96,.99,1);
  float2 uv=(p.xy-float2(960,540))/1080.0;
  float3 ro=float3(.67*sin(t*.75),1.76+.07*cos(t*3),t*6);
  float3 accum=0;
  [loop]for(int i=0;i<(int)scale;i++){
    float2 offsets=frac(float2(.753,.57)*(i+1))-.5;
    float2 view=uv+offsets/1080;
    accum+=trace(ro,normalize(float3(view.x+.014*cos(.8*t),-view.y-.024,.79)));
  }
  return float4(accum/scale*(1-.16*dot(uv,uv)),1);
}
