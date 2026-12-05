// Fixed existing BrowserWasm target. Each iframe owns one local managed
// runtime and one projection workspace; no project data is sent via HTTP.
import { dotnet } from './_framework/dotnet.js';
let bridgeReady,ready,generation=0;
function bridge(){
  return bridgeReady??=(async()=>{
    const runtime=await dotnet.create();
    runtime.setModuleImports('confectory.browser.platform',{request(){throw Error('Platform I/O not used by ElementView')},run(){throw Error('No external loop')}});
    runtime.setModuleImports('confectory.browser.dom',{render(){throw Error('Native output is pulled by the local View adapter')}});
    const exports=await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName);
    return exports.Confectory.Browser.Bridge;
  })();
}
export function connect(){
  return ready??=(async()=>{
    const native=await bridge(),epoch=++generation;
    if(native.Initialize()!==0)throw Error('Native ElementView initialization failed');
    return {
      call(operation,input={}){
        if(epoch!==generation)throw Error('Retired local View authority');
        const result=JSON.parse(native.Request(operation,JSON.stringify(input)));if(result.error)throw Error(result.error);return result
      },
      close(){
        if(epoch!==generation)return true;
        if(!native.Close())return false;
        generation++;ready=null;return true;
      }
    };
  })();
}
