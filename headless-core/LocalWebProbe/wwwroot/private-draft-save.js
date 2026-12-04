'use strict';
// Browser-owned implementation of the native Save lifecycle. No fetch,
// server path, authentication token, session, proposal or source file.
// Web Locks gives a cooperating same-origin exclusive checkpoint owner;
// localStorage synchronous writes finish before the input handler returns.
class PrivateDraftSave {
  static MaxBytes=1024*1024;
  static MaxChanges=256;
  static CheckContract(contract){
    return contract?.pack==='Confectory.Save'&&contract.adapter==='browser-semantic-v1'&&contract.schema===1&&
      ['Location','Write','WriteChecked','Read','Restore','Acknowledge'].every(name=>contract.operations?.some(x=>x.id==='Confectory.Save::'+name));
  }
  constructor(contract,scope,participant,onChange){
    if(!PrivateDraftSave.CheckContract(contract)||typeof scope!=='string'||!scope||typeof participant!=='string'||!participant||
       !navigator.locks||!crypto.randomUUID)throw Error('로컬 Save 보관을 지원하지 않는 환경');
    this.prefix='confectory-save-v1:'+encodeURIComponent(scope)+':'+encodeURIComponent(participant)+':';
    this.scope=scope;this.participant=participant;this.onChange=onChange;
    this.entries=new Map();this.key=null;this.raw=null;this.release=null;this.failed=false;this.claiming=false;
  }
  Location(id){return this.prefix+id}
  static Unit(id,field){return JSON.stringify([id,field])}
  Decode(key,raw){
    if(typeof raw!=='string'||raw.length>PrivateDraftSave.MaxBytes)throw Error('로컬 초안 크기/형식 확인 필요');
    const r=JSON.parse(raw);
    if(r.schema!==1||r.adapter!=='browser-semantic-v1'||r.scope!==this.scope||r.participant!==this.participant||
       key!==this.Location(r.id)||!/^[a-f0-9-]{36}$/.test(r.id)||!Number.isFinite(r.updated)||
       !Array.isArray(r.changes)||r.changes.length>PrivateDraftSave.MaxChanges)throw Error('로컬 초안 범위/형식 불일치');
    const seen=new Set();
    for(const d of r.changes){
      const unit=PrivateDraftSave.Unit(d?.id,d?.field);
      if(typeof d?.id!=='string'||!d.id||d.id.length>512||typeof d.field!=='string'||!d.field||d.field.length>512||
         typeof d.type!=='string'||!Number.isSafeInteger(d.base)||d.base<0||!Array.isArray(d.basis)||d.basis.length>128||
         !Object.hasOwn(d,'original')||typeof d.raw!=='object'||!d.raw||typeof d.raw.input!=='string'||
         !d.proof||seen.has(unit)||d.basis.some(b=>typeof b.id!=='string'||typeof b.field!=='string'||!Number.isSafeInteger(b.version)||b.version<0))
        throw Error('로컬 초안 변경 단위 확인 필요');
      seen.add(unit);
    }
    return r;
  }
  Read(key=this.key){
    if(!key?.startsWith(this.prefix))throw Error('다른 로컬 초안 범위');
    const raw=localStorage.getItem(key);return raw===null?null:this.Decode(key,raw);
  }
  List(){
    const candidates=[];
    for(let i=0;i<localStorage.length;i++){
      const key=localStorage.key(i);if(!key?.startsWith(this.prefix)||key===this.key)continue;
      const raw=localStorage.getItem(key);
      if(raw===null)continue;
      try{const r=this.Decode(key,raw);if(r.changes.length)candidates.push({key,count:r.changes.length,updated:r.updated,valid:true})}
      catch{candidates.push({key,count:0,updated:0,valid:false})}
    }
    return candidates.sort((a,b)=>b.updated-a.updated);
  }
  async Lease(key){
    let hold,notify;
    const acquired=new Promise(resolve=>notify=resolve);
    const lifetime=new Promise(resolve=>hold=resolve);
    void navigator.locks.request(key,{mode:'exclusive',ifAvailable:true},async lock=>{
      notify(Boolean(lock));if(lock)await lifetime;
    }).catch(()=>notify(false));
    return await acquired?hold:null;
  }
  async Start(){
    if(this.key)return;
    const key=this.Location(crypto.randomUUID()),release=await this.Lease(key);
    if(!release)throw Error('로컬 초안 소유권 확인 실패');
    this.key=key;this.release=release;this.raw=null;
  }
  async Restore(key){
    if(this.claiming||this.entries.size)throw Error('현재 초안을 먼저 보관하고 별도 작업공간에서 복원하세요.');
    this.claiming=true;
    try{
      if(!key.startsWith(this.prefix)||key===this.key)throw Error('다른 로컬 초안 범위');
      const release=await this.Lease(key);
      if(!release)throw Error('다른 브라우저 창에서 사용 중인 로컬 초안');
      try{
        const raw=localStorage.getItem(key),r=this.Decode(key,raw);
        this.release?.();this.release=release;this.key=key;this.raw=raw;this.failed=false;
        this.entries=new Map(r.changes.map(d=>[PrivateDraftSave.Unit(d.id,d.field),d]));return r.changes;
      }catch(error){release();throw error}
    }finally{this.claiming=false;this.onChange()}
  }
  Write(){return this.WriteChecked(this.raw)}
  WriteChecked(expected){
    if(!this.key||!this.release){this.failed=true;this.onChange();return false}
    try{
      // Cooperating writer is leased, and unrelated/uncertain writes
      // are refused rather than overwritten (same-account trust limit).
      if(expected!==this.raw||localStorage.getItem(this.key)!==expected)throw Error('로컬 초안 CAS 충돌');
      if(this.entries.size>PrivateDraftSave.MaxChanges)throw Error('로컬 초안 항목 제한');
      const changes=[...this.entries.values()];
      const raw=changes.length?JSON.stringify({schema:1,adapter:'browser-semantic-v1',scope:this.scope,participant:this.participant,
        id:this.key.slice(this.prefix.length),updated:Date.now(),changes}):null;
      if(raw!==null&&raw.length>PrivateDraftSave.MaxBytes)throw Error('로컬 초안 용량 제한');
      if(raw===null)localStorage.removeItem(this.key);else localStorage.setItem(this.key,raw);
      this.raw=raw;this.failed=false;this.onChange();return true;
    }catch{this.failed=true;this.onChange();return false}
  }
  Update(entry){
    const key=PrivateDraftSave.Unit(entry.id,entry.field),prior=this.entries.get(key);
    if(prior&&JSON.stringify(prior)===JSON.stringify(entry))return !this.failed;
    this.entries.set(key,structuredClone(entry));return this.Write();
  }
  Acknowledge(id,field){
    const key=PrivateDraftSave.Unit(id,field);
    if(!this.entries.delete(key))return !this.failed;
    return this.Write();
  }
  Safe(){try{return !this.failed&&this.release!==null&&localStorage.getItem(this.key)===this.raw}catch{return false}}
  Close(){this.release?.();this.release=null;this.key=null;this.raw=null;this.entries.clear()}
}
