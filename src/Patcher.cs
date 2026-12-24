using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace WeGameShoutTool
{
    public sealed class CompatibilityDiagnosisException : InvalidOperationException
    {
        public CompatibilityDiagnosisException(string report)
            : base(report)
        {
        }
    }

    public static class Patcher
    {
        private const string Endpoint = "http://127.0.0.1:27777/phrases";
        private const string ResultEndpoint = "http://127.0.0.1:27777/sync-result?code=";
        public const int NoSaveNeededResultCode = -2;
        public const int ReadbackMismatchResultCode = -3;
        public const int MaxPhraseLength = 150;
        public const int WeGameMaxPhraseLength = 50;
        public const int AllAudiencePrefixLength = 5;
        public const int PagePollIntervalMilliseconds = 10000;
        public const int PageOperationTimeoutMilliseconds = 15000;
        public const int PageHeartbeatTimeoutMilliseconds = 25000;
        private const string OldImport = "j as je,k as Kt";
        private const string NewImport = "j as je,g as WgAuth,k as Kt";
        private const string OldRead = "je(()=>zt(),null,{})";
        private const string NewRead = "je(async()=>{await WgAuth();return zt()},null,{})";
        private const string OldSave = "I=()=>{const p={},x={title:c.value.title,key:c.value.key,...c.value.contents.reduce((W,ee,we)=>({...W,[we]:ee}),p)};ft(x)}";
        private const string NewSave = "I=async()=>{const p={},x={title:c.value.title,key:c.value.key,...c.value.contents.reduce((W,ee,we)=>({...W,[we]:ee}),p)};try{await WgAuth();const W=await ft(x),ee=W?.result?.error_code;return qe.info({description:ee===0?\"喊话已保存\":\"保存失败，错误码：\"+(ee??\"未知\")}),W}catch(W){qe.info({description:\"保存失败，请重试\"})}}";
        private const string CurrentOldSave = "I=()=>{const p={},x={title:d.value.title,key:d.value.key,...d.value.contents.reduce((W,ee,we)=>({...W,[we]:ee}),p)};ft(x)}";
        private const string CurrentNewSave = "I=async()=>{const p={},x={title:d.value.title,key:d.value.key,...d.value.contents.reduce((W,ee,we)=>({...W,[we]:ee}),p)};try{await WgAuth();const W=await ft(x),ee=W?.result?.error_code;return qe.info({description:ee===0?\"喊话已保存\":\"保存失败，错误码：\"+(ee??\"未知\")}),W}catch(W){qe.info({description:\"保存失败，请重试\"})}}";
        private const string OldMount = "ct(()=>{no(\"setting\"),U(),o()});";
        private const string LegacyMount = "ct(async()=>{try{const w=await fetch(\"" + Endpoint + "\",{cache:\"no-store\"}).then(v=>{if(!v.ok)throw Error(v.status);return v.json()});await WgAuth();const v=await ft(w),X=v?.result?.error_code;qe.info({description:X===0?\"已从喊话工具同步\":\"同步失败，错误码：\"+(X??\"未知\")})}catch(w){console.error(\"喊话工具同步失败\",w)}no(\"setting\"),U(),o()});";
        private const string LegacyOldMount = "ct(()=>{const s=async()=>{try{const w=await fetch(\"" + Endpoint + "\",{cache:\"no-store\"}).then(v=>{if(!v.ok)throw Error(v.status);return v.json()});await WgAuth();const v=await ft(w),X=v?.result?.error_code;fetch(\"" + ResultEndpoint + "\"+(X??-1),{cache:\"no-store\"}),globalThis.__WG_SHOUT_FORCE_V1__||(qe.info({description:X===0?\"已从喊话工具同步 强力覆盖已生效\":\"同步失败，错误码：\"+(X??\"未知\")}),globalThis.__WG_SHOUT_FORCE_V1__=1)}catch(w){console.error(\"喊话工具同步失败\",w)}};globalThis.__wgst&&clearInterval(globalThis.__wgst),s(),globalThis.__wgst=setInterval(s,10000),no(\"setting\"),U(),o()});";
        private const string V2NewMount = "ct(()=>{const s=async()=>{try{const w=await fetch(\"" + Endpoint + "\",{cache:\"no-store\"}).then(v=>{if(!v.ok)throw Error(v.status);return v.json()});await WgAuth();const b=await zt(),p=b&&typeof b===\"object\"?b:{},x={...p,...w,title:p.title??w.title,key:p.key??w.key},v=await ft(x),X=v?.result?.error_code;fetch(\"" + ResultEndpoint + "\"+(X??-1),{cache:\"no-store\"}),X===0?(qe.info({description:\"已从喊话工具同步 强力覆盖已生效\"}),globalThis.__WG_SHOUT_FORCE_V1__=1):qe.info({description:\"保存失败，错误码：\"+(X??\"未知\")})}catch(w){console.error(\"喊话工具同步失败\",w)}};globalThis.__WG_SHOUT_PAYLOAD_V2__=1,globalThis.__wgst&&clearInterval(globalThis.__wgst),s(),globalThis.__wgst=setInterval(s,10000),no(\"setting\"),U(),o()});";
        private const string CurrentMount = "dt(()=>{no(\"setting\"),U(),o()});";
        private const string LegacyOldCurrentMount = "dt(()=>{const s=async()=>{try{const w=await fetch(\"" + Endpoint + "\",{cache:\"no-store\"}).then(v=>{if(!v.ok)throw Error(v.status);return v.json()});await WgAuth();const v=await ft(w),X=v?.result?.error_code;fetch(\"" + ResultEndpoint + "\"+(X??-1),{cache:\"no-store\"}),globalThis.__WG_SHOUT_FORCE_V1__||(qe.info({description:X===0?\"已从喊话工具同步 强力覆盖已生效\":\"同步失败，错误码：\"+(X??\"未知\")}),globalThis.__WG_SHOUT_FORCE_V1__=1)}catch(w){console.error(\"喊话工具同步失败\",w)}};globalThis.__wgst&&clearInterval(globalThis.__wgst),s(),globalThis.__wgst=setInterval(s,10000),no(\"setting\"),U(),o()});";
        private const string V2CurrentNewMount = "dt(()=>{const s=async()=>{try{const w=await fetch(\"" + Endpoint + "\",{cache:\"no-store\"}).then(v=>{if(!v.ok)throw Error(v.status);return v.json()});await WgAuth();const b=await zt(),p=b&&typeof b===\"object\"?b:{},x={...p,...w,title:p.title??w.title,key:p.key??w.key},v=await ft(x),X=v?.result?.error_code;fetch(\"" + ResultEndpoint + "\"+(X??-1),{cache:\"no-store\"}),X===0?(qe.info({description:\"已从喊话工具同步 强力覆盖已生效\"}),globalThis.__WG_SHOUT_FORCE_V1__=1):qe.info({description:\"保存失败，错误码：\"+(X??\"未知\")})}catch(w){console.error(\"喊话工具同步失败\",w)}};globalThis.__WG_SHOUT_PAYLOAD_V2__=1,globalThis.__wgst&&clearInterval(globalThis.__wgst),s(),globalThis.__wgst=setInterval(s,10000),no(\"setting\"),U(),o()});";
        private const string LegacyNewMountV3 = "ct(()=>{const s=async()=>{if(globalThis.__wgstBusy)return;globalThis.__wgstBusy=1;const r=n=>fetch(\"" + ResultEndpoint + "?code=\"+n,{cache:\"no-store\"}).catch(()=>{});try{const w=await fetch(\"" + Endpoint + "\",{cache:\"no-store\"}).then(v=>{if(!v.ok)throw Error(v.status);return v.json()});await WgAuth();const b=await zt(),p=b&&typeof b===\"object\"?b:{},same=Array.from({length:10},(_,i)=>String(p[i]??\"\")===String(w[i]??\"\")).every(Boolean);if(same){r(-2);globalThis.__WG_SHOUT_FORCE_V1__=1;return}const x={...p,...w,title:p.title??w.title,key:p.key??w.key},v=await ft(x),X=v?.result?.error_code??-1;r(X);globalThis.__WG_SHOUT_FORCE_V1__=X===0?1:0}catch(w){console.error(w);r(-1);globalThis.__WG_SHOUT_FORCE_V1__=0}finally{globalThis.__wgstBusy=0}};globalThis.__WG_SHOUT_PAYLOAD_V3__=1,globalThis.__wgst&&clearInterval(globalThis.__wgst),s(),globalThis.__wgst=setInterval(s,10000),no(\"setting\"),U(),o()});";
        private const string LegacyCurrentNewMountV3 = "dt(()=>{const s=async()=>{if(globalThis.__wgstBusy)return;globalThis.__wgstBusy=1;const r=n=>fetch(\"" + ResultEndpoint + "?code=\"+n,{cache:\"no-store\"}).catch(()=>{});try{const w=await fetch(\"" + Endpoint + "\",{cache:\"no-store\"}).then(v=>{if(!v.ok)throw Error(v.status);return v.json()});await WgAuth();const b=await zt(),p=b&&typeof b===\"object\"?b:{},same=Array.from({length:10},(_,i)=>String(p[i]??\"\")===String(w[i]??\"\")).every(Boolean);if(same){r(-2);globalThis.__WG_SHOUT_FORCE_V1__=1;return}const x={...p,...w,title:p.title??w.title,key:p.key??w.key},v=await ft(x),X=v?.result?.error_code??-1;r(X);globalThis.__WG_SHOUT_FORCE_V1__=X===0?1:0}catch(w){console.error(w);r(-1);globalThis.__WG_SHOUT_FORCE_V1__=0}finally{globalThis.__wgstBusy=0}};globalThis.__WG_SHOUT_PAYLOAD_V3__=1,globalThis.__wgst&&clearInterval(globalThis.__wgst),s(),globalThis.__wgst=setInterval(s,10000),no(\"setting\"),U(),o()});";
        private const string NewMount = "ct(()=>{const s=async()=>{if(globalThis.__wgstBusy)return;globalThis.__wgstBusy=1;globalThis.__wgstPageId||(globalThis.__wgstPageId=Math.random().toString(36).slice(2));const page=globalThis.__wgstPageId;const r=n=>{const m=globalThis.__wgstMeta||{};fetch(\"" + ResultEndpoint + "\"+n+\"&operation=\"+encodeURIComponent(m.operationId||\"\")+\"&session=\"+encodeURIComponent(m.sessionId||\"\")+\"&page=\"+encodeURIComponent(page)+\"&version=\"+(m.contentVersion||\"\")+\"&hash=\"+encodeURIComponent(m.contentHash||\"\"),{cache:\"no-store\"}).catch(()=>{})};try{const w=await fetch(\"" + Endpoint + "?page=\"+encodeURIComponent(page),{cache:\"no-store\"}).then(v=>{if(!v.ok)throw Error(v.status);return v.json()});const m=w.__wgst||{};delete w.__wgst;globalThis.__wgstMeta=m;await WgAuth();const b=await zt(),p=b&&typeof b===\"object\"?b:{},q=p.shout_message?JSON.parse(Gt.decode(p.shout_message)):{},same=[0,1,2,3,4,5,6,7,8,9].every(i=>q[i]==w[i]);if(same){r(-2);globalThis.__WG_SHOUT_FORCE_V1__=1;return}const x={...q,...w,title:q.title||w.title,key:q.key||w.key};const v=await ft(x);let X=v?.result?.error_code??-1,after=await zt(),afterPayload=after&&typeof after===\"object\"?after:{};if(X===0&&afterPayload.shout_message){try{afterPayload=JSON.parse(Gt.decode(afterPayload.shout_message))}catch(e){afterPayload={}}}if(X===0&&!([0,1,2,3,4,5,6,7,8,9].every(i=>String(afterPayload[i]??\"\")===String(w[i]??\"\"))))X=-3;r(X);globalThis.__WG_SHOUT_FORCE_V1__=X===0?1:0}catch(w){console.error(w);r(-1);globalThis.__WG_SHOUT_FORCE_V1__=0}finally{globalThis.__wgstBusy=0}};globalThis.__WG_SHOUT_PAYLOAD_V4__=1,globalThis.__wgst&&clearInterval(globalThis.__wgst),s(),globalThis.__wgst=setInterval(s,10000),no(\"setting\"),U(),o()});";
        private const string CurrentNewMount = "dt(()=>{const s=async()=>{if(globalThis.__wgstBusy)return;globalThis.__wgstBusy=1;globalThis.__wgstPageId||(globalThis.__wgstPageId=Math.random().toString(36).slice(2));const page=globalThis.__wgstPageId;const r=n=>{const m=globalThis.__wgstMeta||{};fetch(\"" + ResultEndpoint + "\"+n+\"&operation=\"+encodeURIComponent(m.operationId||\"\")+\"&session=\"+encodeURIComponent(m.sessionId||\"\")+\"&page=\"+encodeURIComponent(page)+\"&version=\"+(m.contentVersion||\"\")+\"&hash=\"+encodeURIComponent(m.contentHash||\"\"),{cache:\"no-store\"}).catch(()=>{})};try{const w=await fetch(\"" + Endpoint + "?page=\"+encodeURIComponent(page),{cache:\"no-store\"}).then(v=>{if(!v.ok)throw Error(v.status);return v.json()});const m=w.__wgst||{};delete w.__wgst;globalThis.__wgstMeta=m;await WgAuth();const b=await zt(),p=b&&typeof b===\"object\"?b:{},q=p.shout_message?JSON.parse(Gt.decode(p.shout_message)):{},same=[0,1,2,3,4,5,6,7,8,9].every(i=>q[i]==w[i]);if(same){r(-2);globalThis.__WG_SHOUT_FORCE_V1__=1;return}const x={...q,...w,title:q.title||w.title,key:q.key||w.key};const v=await ft(x);let X=v?.result?.error_code??-1,after=await zt(),afterPayload=after&&typeof after===\"object\"?after:{};if(X===0&&afterPayload.shout_message){try{afterPayload=JSON.parse(Gt.decode(afterPayload.shout_message))}catch(e){afterPayload={}}}if(X===0&&!([0,1,2,3,4,5,6,7,8,9].every(i=>String(afterPayload[i]??\"\")===String(w[i]??\"\"))))X=-3;r(X);globalThis.__WG_SHOUT_FORCE_V1__=X===0?1:0}catch(w){console.error(w);r(-1);globalThis.__WG_SHOUT_FORCE_V1__=0}finally{globalThis.__wgstBusy=0}};globalThis.__WG_SHOUT_PAYLOAD_V4__=1,globalThis.__wgst&&clearInterval(globalThis.__wgst),s(),globalThis.__wgst=setInterval(s,10000),no(\"setting\"),U(),o()});";
        private static readonly string StrongMount = BuildStrongMount("ct");
        private static readonly string CurrentStrongMount = BuildStrongMount("dt");
        private static readonly string LegacyStrongMountV4 = BuildLegacyStrongMount("ct");
        private static readonly string LegacyCurrentStrongMountV4 = BuildLegacyStrongMount("dt");
        private const string V675OldImport = "import{service as ve,tgp as it,loadjs as el,baseRequest as ut,report as tl}from\"@tencent/wegame-web-sdk\";";
        private const string V675NewImport = "import{service as ve,tgp as it,cookie as WgCk,loadjs as el,baseRequest as ut,report as tl}from\"@tencent/wegame-web-sdk\";const WgAuth=()=>new Promise(a=>it.get({app:\"0\",cmd:\"m_get_client_info\",timeout:5e3,success(e){const d=e?.data,s=(k,v)=>WgCk.set(k,v,{path:\"/\",domain:document.domain});if(!d?.uin)return a(null);s(\"puin\",d.uin),s(\"pkey\",d.pkey),s(\"paid\",d.zone),s(\"tgp_id\",d.tgp_id),s(\"tgp_ticket\",d.tgp_ticket),a(d)},fail:()=>a(null)}));";
        private const string V675OldRead = "Xe(()=>fs(),null,{})";
        private const string V675NewRead = "Xe(async()=>{await WgAuth();return fs()},null,{})";
        private const string V675OldSave = "H=()=>{const b={},L={title:d.value.title,key:d.value.key,...d.value.contents.reduce((V,ae,$e)=>({...V,[$e]:ae}),b)};In(L)}";
        private const string V675NewSave = "H=async()=>{const b={},L={title:d.value.title,key:d.value.key,...d.value.contents.reduce((V,ae,$e)=>({...V,[$e]:ae}),b)};try{await WgAuth();const V=await In(L),ae=V?.result?.error_code;return Ut.info({description:ae===0?\"喊话已保存\":\"保存失败，错误码：\"+(ae??\"未知\")}),V}catch(V){Ut.info({description:\"保存失败，请重试\"})}}";
        private const string V675OldMount = "je(()=>{er(\"setting\"),v(\"mounted\"),window.addEventListener(\"popstate\",F),window.addEventListener(\"hashchange\",F),y(),x()})";
        private const string V675MountTail = "er(\"setting\"),v(\"mounted\"),window.addEventListener(\"popstate\",F),window.addEventListener(\"hashchange\",F),y(),x()})";
        private const string LegacyMountTail = "no(\"setting\"),U(),o()});";
        private const string V675OldUnmount = ",Xn(()=>{window.removeEventListener(\"popstate\",F)";
        private const string V675NewUnmount = ",Xn(()=>{globalThis.__wgst&&clearInterval(globalThis.__wgst),window.removeEventListener(\"popstate\",F)";
        private static readonly string V675StrongMount = BuildV675StrongMount();

        private static string BuildV675StrongMount()
        {
            return "je(()=>{const s=async()=>{const g=globalThis;if(g._wB)return;g._wB=1;const p=g._wP||=Math.random(),C={cache:\"no-store\"},A=typeof o==\"object\"?o?.value?.announce:null,Q=(typeof r==\"object\"&&r?.value!=null?\"&pure=\"+ +(r.value==1):\"\")+(A!=null&&A!=100?\"&ann=\"+ +((A.user??A)==1):\"\");let M,t=\"query\",z=0;const R=(n,u)=>M?.resultUrl&&fetch(M.resultUrl+n+\"&stage=\"+t+(u?\"&timeout=1\":\"\")+Q,C).catch(()=>{}),T=Date.now(),I=setTimeout(()=>{z=1;R(-4,1)},15e3);try{const a=await fetch(\"" + Endpoint + "?page=\"+p+(g._wH&&T-g._wT<2e4?\"&h=\"+g._wH:\"\")+Q,C);if(a.status===204||a.status==409||a.status==423)return;if(!a.ok)throw a.status;const w=await a.json();M=w.__wgst||{};delete w.__wgst;if(z)return R(-4);t=\"login\";if(!await WgAuth()||z)return z?R(-4):R(-1);t=\"read\";const b=await fs();if(z)return R(-4);const c=b?.result?.error_code;if(!b||c&&c!==8000004)throw t;t=\"decode\";const D=b=>b.shout_message?JSON.parse(On.decode(b.shout_message)):{},S=v=>(\"\"+(v??\"\")).trim(),q=D(b);q.title===\"自定义\"&&delete q.title;const eq=d=>[...\"0123456789\"].every(i=>S(d[i])==S(w[i]));if(Date.now()-T>=15e3){z=1;return R(-4,1)}if(eq(q)){g._wH=M.contentHash;g._wT=Date.now();t=\"compare\";R(-2);return}const pl={...q,...w,title:q.title||w.title,key:q.key||w.key};t=\"save\";const res=await In(pl);let n=res?.result?.error_code??-1;if(n===0){t=\"readback\";const d=await fs();if(!d||d.result?.error_code)throw t;if(eq(D(d))){g._wH=M.contentHash;g._wT=Date.now();t=\"verified\";typeof m==\"function\"&&await m().catch(()=>{})}else n=-3}R(n)}catch(e){R(-1)}finally{g._wB=0;clearTimeout(I)}};clearInterval(globalThis.__wgst),s(),globalThis.__wgst=setInterval(s,1500)," + V675MountTail;
        }

        private static string BuildDynamicWgAuth(string tgpVar)
        {
            return "const WgAuth=()=>new Promise(a=>" + tgpVar + ".get({app:\"0\",cmd:\"m_get_client_info\",success(e){const d=e?.data,s=(k,v)=>WgCk.set(k,v,{path:\"/\",domain:document.domain});if(!d?.uin)return a(null);s(\"puin\",d.uin),s(\"pkey\",d.pkey),s(\"paid\",d.zone),s(\"tgp_id\",d.tgp_id),s(\"tgp_ticket\",d.tgp_ticket),a(d)},fail(){a(null)}}));";
        }

        private static string BuildDynamicSplitStrongMount(
            string onMountFn,
            string mountTail,
            string getFn,
            string saveFn,
            string codecVar,
            string pureModeVar,
            string settingDataVar,
            string executeCurAnnounceVar)
        {
            return onMountFn + "(()=>{const g=globalThis,s=async()=>{if(g._wB)return;g._wB=1;const p=g._wP||=Math.random(),C={cache:\"no-store\"},A=" + settingDataVar + "?.value?.announce,Q=(" + pureModeVar + "?.value!=null?\"&pure=\"+ +(" + pureModeVar + ".value==1):\"\")+(A!=null&&A!=100?\"&ann=\"+ +((A.user??A)==1):\"\");let M,t=\"query\",z=0;const R=(n,u)=>M?.resultUrl&&fetch(M.resultUrl+n+\"&stage=\"+t+(u?\"&timeout=1\":\"\")+Q,C).catch(()=>{}),T=Date.now(),I=setTimeout(()=>{z=1;R(-4,1)},15e3);try{const a=await fetch(\"" + Endpoint + "?page=\"+p+(g._wH&&T-g._wT<2e4?\"&h=\"+g._wH:\"\")+Q,C);if(a.status===204||a.status==409||a.status==423)return;if(!a.ok)throw a.status;const w=await a.json();M=w.__wgst||{};delete w.__wgst;if(z)return R(-4);t=\"login\";if(!await WgAuth()||z)return z?R(-4):R(-1);t=\"read\";const b=await " + getFn + "();if(z)return R(-4);const c=b?.result?.error_code;if(!b||c&&c!==8000004)throw t;t=\"decode\";const D=b=>b.shout_message?JSON.parse(" + codecVar + ".decode(b.shout_message)):{},S=v=>(\"\"+(v??\"\")).trim(),q=D(b);q.title===\"自定义\"&&delete q.title;const E=d=>[...\"0123456789\"].every(i=>S(d[i])==S(w[i]));if(Date.now()-T>=15e3){z=1;return R(-4,1)}if(E(q)){g._wH=M.contentHash,g._wT=Date.now(),t=\"compare\",R(-2);return}t=\"save\";let n=(await " + saveFn + "({...q,...w,title:q.title||w.title,key:q.key||w.key}))?.result?.error_code??-1;if(n===0){t=\"readback\";const d=await " + getFn + "();if(!d||d.result?.error_code)throw t;E(D(d))?(g._wH=M.contentHash,g._wT=Date.now(),t=\"verified\",await " + executeCurAnnounceVar + "().catch(()=>{})):n=-3}R(n)}catch(e){R(-1)}finally{g._wB=0;clearTimeout(I)}};g.__wgst&&clearInterval(g.__wgst),s(),g.__wgst=setInterval(s,1500)," + mountTail;
        }

        private static string BuildStrongMount(string mount)
        {
            return mount + "(()=>{const s=async()=>{const g=globalThis;g.__wgstPageId||(g.__wgstPageId=Math.random().toString(36).slice(2));const p=g.__wgstPageId;let m,t=\"query\",z=0;const r=(n,tm)=>m&&m.resultUrl&&fetch(m.resultUrl+n+\"&stage=\"+t+(tm?\"&timeout=1\":\"\"),{cache:\"no-store\"}).catch(()=>{}),start=Date.now(),timer=setTimeout(()=>{z=1;r(-4,true)}," + PageOperationTimeoutMilliseconds.ToString(CultureInfo.InvariantCulture) + ");try{const a=await fetch(\"" + Endpoint + "?page=\"+p,{cache:\"no-store\"});if(a.status===423||a.status===409)return;if(!a.ok)throw Error(a.status);const w=await a.json();m=w.__wgst||{};delete w.__wgst;if(z){r(-4);return}t=\"login\";const au=await WgAuth();if(z){r(-4);return}if(au===null)throw Error(\"auth\");t=\"read\";const b=await zt();if(z){r(-4);return}const ec=b?.result?.error_code;if(!b||(ec!==void 0&&ec!==0&&ec!==8000004))throw Error(\"read\");t=\"decode\";const q=b?.shout_message?JSON.parse(Gt.decode(b.shout_message)):{};if(q.title===\"自定义\")delete q.title;const k=Object.keys(w).slice(0,10),same=k.every(i=>String(q[i]??\"\").trim()==String(w[i]??\"\").trim());if(Date.now()-start>=" + PageOperationTimeoutMilliseconds.ToString(CultureInfo.InvariantCulture) + "){z=1;r(-4,true);return}if(same){t=\"compare\";r(-2);return}w.title=q.title||w.title;w.key=q.key||w.key;t=\"save\";const v=await ft(w);let n=v?.result?.error_code??-1;if(n===0){t=\"readback\";let d=await zt();const dec=d?.result?.error_code;if(!d||(dec!==void 0&&dec!==0))throw Error(\"readback\");d=d?.shout_message?JSON.parse(Gt.decode(d.shout_message)):d||{};if(!k.every(i=>String(d[i]??\"\").trim()===String(w[i]??\"\").trim()))n=-3;else{t=\"verified\";typeof u==\"function\"&&await u().catch(()=>{})}}r(n)}catch(e){console.error(e);r(-1)}finally{clearTimeout(timer)}};globalThis.__wgst&&clearInterval(globalThis.__wgst),s(),globalThis.__wgst=setInterval(s," + PagePollIntervalMilliseconds.ToString(CultureInfo.InvariantCulture) + ")," + LegacyMountTail;
        }

        private static string BuildLegacyStrongMount(string mount)
        {
            return mount + "(()=>{const s=async()=>{if(globalThis.__wgstBusy)return;if(globalThis.__wgstPausedUntil&&Date.now()<globalThis.__wgstPausedUntil)return;globalThis.__wgstBusy=1;globalThis.__wgstPageId||(globalThis.__wgstPageId=Math.random().toString(36).slice(2));const page=globalThis.__wgstPageId,r=(n,t,u,l)=>{const m=globalThis.__wgstMeta||{};fetch(\"" + ResultEndpoint + "\"+n+\"&operation=\"+encodeURIComponent(m.operationId||\"\")+\"&session=\"+encodeURIComponent(m.sessionId||\"\")+\"&page=\"+encodeURIComponent(page)+\"&version=\"+(m.contentVersion||\"\")+\"&hash=\"+encodeURIComponent(m.contentHash||\"\")+\"&stage=\"+(t||\"unknown\")+(u?\"&timeout=1\":\"\")+(l?\"&late=1\":\"\"),{cache:\"no-store\"}).catch(()=>{})};let t=\"query\",z=false;const timeout=setTimeout(()=>{z=true;globalThis.__WG_SHOUT_FORCE_V1__=0;r(-4,t,true)}," + PageOperationTimeoutMilliseconds + ");try{const response=await fetch(\"" + Endpoint + "?page=\"+encodeURIComponent(page),{cache:\"no-store\"});if(response.status===423){globalThis.__wgstPausedUntil=Date.now()+" + PagePollIntervalMilliseconds + ";return}if(!response.ok)throw Error(response.status);const w=await response.json();if(z){r(-4,t,false,true);return}const m=w.__wgst||{};delete w.__wgst;globalThis.__wgstMeta=m;t=\"login\";await WgAuth();if(z){r(-4,t,false,true);return}t=\"read\";const b=await zt();if(z){r(-4,t,false,true);return}const p=b&&typeof b===\"object\"?b:{};t=\"decode\";const q=p.shout_message?JSON.parse(Gt.decode(p.shout_message)):{},same=[0,1,2,3,4,5,6,7,8,9].every(i=>q[i]==w[i]);if(same){r(-2,\"compare\");globalThis.__WG_SHOUT_FORCE_V1__=z?0:1;return}const x={...q,...w,title:q.title||w.title,key:q.key||w.key};t=\"save\";const v=await ft(x);let X=v?.result?.error_code??-1;if(X===0){t=\"readback\";let after=await zt(),afterPayload=after&&typeof after===\"object\"?after:{};if(afterPayload.shout_message){try{afterPayload=JSON.parse(Gt.decode(afterPayload.shout_message))}catch(e){afterPayload={}}}if(!([0,1,2,3,4,5,6,7,8,9].every(i=>String(afterPayload[i]??\"\")===String(w[i]??\"\"))))X=-3}r(X,X===0?\"verified\":t,false,z);globalThis.__WG_SHOUT_FORCE_V1__=z?0:X===0?1:0}catch(w){console.error(w);r(-1,t,false,z);globalThis.__WG_SHOUT_FORCE_V1__=0}finally{clearTimeout(timeout);globalThis.__wgstBusy=0}};globalThis.__WG_SHOUT_PAYLOAD_V4__=1,globalThis.__wgst&&clearInterval(globalThis.__wgst),s(),globalThis.__wgst=setInterval(s," + PagePollIntervalMilliseconds + "),no(\"setting\"),U(),o()});";
        }

        private sealed class CacheScanDiagnostics
        {
            public int BrowserCacheDirectoryCount;
            public int CacheDataDirectoryCount;
            public int ReadableGzipFileCount;
            public int SettingPageCount;
            public int SaveInterfaceCount;
            public int LockedFileCount;
            public int LegacySingleBundlePageCount;
            public int SplitV675PageCount;
            public DateTime NewestSettingPageFileWriteTime;
            public DateTime NewestSplitSettingPageFileWriteTime;
        }

        public static string PatchSourceForTesting(string source)
        {
            if (source == null)
            {
                throw new ArgumentNullException("source");
            }

            if (IsFullyPatched(source))
            {
                return source;
            }

            bool looksCompatibleV675 = (source.Contains(V675OldImport) || source.Contains("cookie as WgCk"))
                && (source.Contains(V675OldRead) || source.Contains(V675NewRead))
                && (source.Contains("Ls=!1") || source.Contains("Ls=!0"))
                && source.Contains("On.decode(")
                && (source.Contains(V675OldSave) || source.Contains(V675NewSave))
                && source.Contains(V675MountTail);
            if (looksCompatibleV675)
            {
                string v675Result = source;
                if (!v675Result.Contains(V675NewImport))
                {
                    if (v675Result.Contains(V675OldImport))
                    {
                        v675Result = ReplaceExactlyOnce(v675Result, V675OldImport, V675NewImport, "新版登录初始化导入");
                    }
                    else
                    {
                        v675Result = TryUpgradeV675ImportBlock(v675Result);
                    }
                }
                if (!v675Result.Contains(V675NewRead))
                {
                    v675Result = ReplaceExactlyOnce(v675Result, V675OldRead, V675NewRead, "新版读取前登录初始化");
                }
                if (v675Result.Contains("Ls=!1"))
                {
                    v675Result = ReplaceExactlyOnce(v675Result, "Ls=!1", "Ls=!0", "新版自定义按钮");
                }
                if (v675Result.Contains("l=b=>!0"))
                {
                    v675Result = ReplaceExactlyOnce(v675Result, "l=b=>!0", "l=b=>f.value[b]", "新版输入模式");
                }
                if (v675Result.Contains("if(b===Be){") && !v675Result.Contains("if(!1&&b===Be){"))
                {
                    v675Result = ReplaceExactlyOnce(v675Result, "if(b===Be){", "if(!1&&b===Be){", "新版自定义方案保留");
                }
                const string v675OldInitList = "ee=()=>{const b=[...a.value];x.value=b,F.value=x.value.findIndex(L=>L.title===d.value.title)}";
                const string v675NewInitList = "ee=()=>{const b=[...a.value,{title:Be,list:d.value.contents}];x.value=b,F.value=b.length-1}";
                if (v675Result.Contains(v675OldInitList))
                {
                    v675Result = ReplaceExactlyOnce(v675Result, v675OldInitList, v675NewInitList, "新版页面列表视图接管");
                }
                if (!v675Result.Contains(V675NewSave))
                {
                    v675Result = ReplaceExactlyOnce(v675Result, V675OldSave, V675NewSave, "新版保存反馈");
                }
                if (!v675Result.Contains(V675StrongMount))
                {
                    if (v675Result.Contains(V675OldMount))
                    {
                        v675Result = ReplaceExactlyOnce(v675Result, V675OldMount, V675StrongMount, "新版强力覆盖同步");
                    }
                    else
                    {
                        v675Result = ReplaceStructuredMountBlock(v675Result, "je(()=>{", V675MountTail, V675StrongMount, "升级新版强力覆盖同步");
                    }
                }
                if (v675Result.Contains(V675OldUnmount) && !v675Result.Contains(V675NewUnmount))
                {
                    v675Result = ReplaceExactlyOnce(v675Result, V675OldUnmount, V675NewUnmount, "新版卸载清理定时器");
                }
                if (!IsFullyPatched(v675Result))
                {
                    throw new InvalidOperationException("补丁结果未通过完整性检查，已停止修改。");
                }
                return v675Result;
            }

            string dynamicSplitPatched;
            if (IsModernSplitSettingPage(source) && TryPatchModernSplitBundle(source, out dynamicSplitPatched))
            {
                if (!IsFullyPatched(dynamicSplitPatched))
                {
                    throw new InvalidOperationException("动态拆分包补丁结果未通过完整性检查，已停止修改。");
                }
                return dynamicSplitPatched;
            }

            bool looksCompatible = source.Contains("_plugin-vue_export-helper")
                && (source.Contains(OldRead) || source.Contains(NewRead))
                && (source.Contains("Ln=!1") || source.Contains("Ln=!0"))
                && source.Contains("m as Gt")
                && (source.Contains(OldSave) || source.Contains(NewSave)
                    || source.Contains(CurrentOldSave) || source.Contains(CurrentNewSave));
            if (!looksCompatible)
            {
                throw new InvalidOperationException("当前 WeGame 版本与本工具的安全特征不匹配，已停止修改。");
            }

            string result = source;
            if (!result.Contains(NewImport))
            {
                result = ReplaceExactlyOnce(result, OldImport, NewImport, "登录初始化导入");
            }
            if (!result.Contains(NewRead))
            {
                result = ReplaceExactlyOnce(result, OldRead, NewRead, "读取前登录初始化");
            }
            if (result.Contains("Ln=!1"))
            {
                result = ReplaceExactlyOnce(result, "Ln=!1", "Ln=!0", "自定义按钮");
            }
            if (result.Contains("e=p=>!0"))
            {
                result = ReplaceExactlyOnce(result, "e=p=>!0", "e=p=>A.value[p]", "输入模式");
            }
            if (result.Contains("if(p===he){") && !result.Contains("if(!1&&p===he){"))
            {
                result = ReplaceExactlyOnce(result, "if(p===he){", "if(!1&&p===he){", "自定义方案保留");
            }
            if (!result.Contains(NewSave) && !result.Contains(CurrentNewSave))
            {
                if (result.Contains(OldSave))
                {
                    result = ReplaceExactlyOnce(result, OldSave, NewSave, "保存反馈");
                }
                else if (result.Contains(CurrentOldSave))
                {
                    result = ReplaceExactlyOnce(result, CurrentOldSave, CurrentNewSave, "当前版保存反馈");
                }
            }
            if (result.Contains(LegacyNewMountV3))
            {
                result = ReplaceExactlyOnce(result, LegacyNewMountV3, StrongMount, "升级 V6.22 强力覆盖同步");
            }
            else if (result.Contains(LegacyCurrentNewMountV3))
            {
                result = ReplaceExactlyOnce(result, LegacyCurrentNewMountV3, CurrentStrongMount, "升级 V6.22 当前版强力覆盖同步");
            }
            else if (result.Contains(V2NewMount))
            {
                result = ReplaceExactlyOnce(result, V2NewMount, StrongMount, "升级 V6.17 强力覆盖同步");
            }
            else if (result.Contains(V2CurrentNewMount))
            {
                result = ReplaceExactlyOnce(result, V2CurrentNewMount, CurrentStrongMount, "升级 V6.17 当前版强力覆盖同步");
            }
            else if (result.Contains(LegacyMount))
            {
                result = ReplaceExactlyOnce(result, LegacyMount, StrongMount, "强力覆盖同步");
            }
            else if (result.Contains(LegacyOldMount))
            {
                result = ReplaceExactlyOnce(result, LegacyOldMount, StrongMount, "升级旧版强力覆盖同步");
            }
            else if (result.Contains(CurrentMount))
            {
                result = ReplaceExactlyOnce(result, CurrentMount, CurrentStrongMount, "当前版强力覆盖同步");
            }
            else if (result.Contains(LegacyOldCurrentMount))
            {
                result = ReplaceExactlyOnce(result, LegacyOldCurrentMount, CurrentStrongMount, "升级当前版强力覆盖同步");
            }
            else if (result.Contains(LegacyStrongMountV4))
            {
                result = ReplaceExactlyOnce(result, LegacyStrongMountV4, StrongMount, "升级 V4 页面同步超时检查");
            }
            else if (result.Contains(LegacyCurrentStrongMountV4))
            {
                result = ReplaceExactlyOnce(result, LegacyCurrentStrongMountV4, CurrentStrongMount, "升级当前版 V4 页面同步超时检查");
            }
            else if (!result.Contains(Endpoint))
            {
                result = ReplaceExactlyOnce(result, OldMount, StrongMount, "本地同步入口");
            }
            else if (!result.Contains(StrongMount) && !result.Contains(CurrentStrongMount))
            {
                if (result.Contains("dt(()=>{") && result.Contains(LegacyMountTail))
                {
                    result = ReplaceStructuredMountBlock(result, "dt(()=>{", LegacyMountTail, CurrentStrongMount, "结构化升级当前版强力覆盖同步");
                }
                else if (result.Contains("ct(()=>{") && result.Contains(LegacyMountTail))
                {
                    result = ReplaceStructuredMountBlock(result, "ct(()=>{", LegacyMountTail, StrongMount, "结构化升级旧版强力覆盖同步");
                }
            }

            if (!IsFullyPatched(result))
            {
                throw new InvalidOperationException("补丁结果未通过完整性检查，已停止修改。");
            }
            return result;
        }

        private static string TryUpgradeV675ImportBlock(string source)
        {
            const string sdkImportPrefix = "import{service as ve,tgp as it,cookie as WgCk,loadjs as el,baseRequest as ut,report as tl}from\"@tencent/wegame-web-sdk\";const WgAuth=()=>new Promise(";
            const string sdkImportEnd = "fail(){a(null)}})});";
            int start = source.IndexOf(sdkImportPrefix, StringComparison.Ordinal);
            if (start < 0)
            {
                throw new InvalidOperationException("新版登录初始化导入的版本特征不是唯一匹配，已停止修改。");
            }
            int end = source.IndexOf(sdkImportEnd, start, StringComparison.Ordinal);
            if (end < 0)
            {
                throw new InvalidOperationException("新版登录初始化导入的结尾特征不完整，已停止修改。");
            }
            return source.Substring(0, start) + V675NewImport + source.Substring(end + sdkImportEnd.Length);
        }

        private static string ReplaceStructuredMountBlock(string source, string mountStartPrefix, string mountTail, string replacement, string label)
        {
            int tailIndex = source.IndexOf(mountTail, StringComparison.Ordinal);
            if (tailIndex < 0 || source.IndexOf(mountTail, tailIndex + mountTail.Length, StringComparison.Ordinal) >= 0)
            {
                throw new InvalidOperationException(label + "的挂载尾部特征不是唯一匹配，已停止修改。");
            }
            int startIndex = source.LastIndexOf(mountStartPrefix, tailIndex, StringComparison.Ordinal);
            if (startIndex < 0)
            {
                throw new InvalidOperationException(label + "的挂载起始特征未找到，已停止修改。");
            }
            string existingBlock = source.Substring(startIndex, (tailIndex + mountTail.Length) - startIndex);
            if (!existingBlock.Contains(Endpoint) && existingBlock != (mountStartPrefix + mountTail))
            {
                throw new InvalidOperationException(label + "的挂载范围不匹配已知结构，已停止修改。");
            }
            return source.Substring(0, startIndex) + replacement + source.Substring(tailIndex + mountTail.Length);
        }

        public static string ValidatePhrasesForTesting(string[] phrases)
        {
            if (phrases == null || phrases.Length != 10)
            {
                return "必须正好填写 10 条喊话。";
            }
            for (int i = 0; i < phrases.Length; i++)
            {
                string value = phrases[i] == null ? string.Empty : phrases[i].Trim();
                if (value.Length == 0)
                {
                    return "第 " + (i + 1).ToString(CultureInfo.InvariantCulture) + " 条不能为空。";
                }
                if (value.Length > MaxPhraseLength)
                {
                    return "第 " + (i + 1).ToString(CultureInfo.InvariantCulture) + " 条超过 " + MaxPhraseLength.ToString(CultureInfo.InvariantCulture) + " 个字符。";
                }
                if (HasAllPrefix(value) && value.Substring(4).Trim().Length == 0)
                {
                    return "第 " + (i + 1).ToString(CultureInfo.InvariantCulture) + " 条只有 /all，没有实际喊话内容。";
                }
                if (value.IndexOf('\r') >= 0 || value.IndexOf('\n') >= 0)
                {
                    return "单条喊话不能包含换行。";
                }
            }
            return null;
        }

        public static string ValidatePhrasesForWeGameForTesting(string[] phrases)
        {
            string validation = ValidatePhrasesForTesting(phrases);
            if (validation != null)
            {
                return validation;
            }
            for (int i = 0; i < phrases.Length; i++)
            {
                string value = phrases[i] == null ? string.Empty : phrases[i].Trim();
                if (value.Length > WeGameMaxPhraseLength)
                {
                    return "第 " + (i + 1).ToString(CultureInfo.InvariantCulture)
                        + " 条超过 WeGame 当前每条 " + WeGameMaxPhraseLength.ToString(CultureInfo.InvariantCulture)
                        + " 个字符的限制，请先缩短后再应用。";
                }
            }
            return null;
        }

        public static string BuildPhrasesJson(string[] phrases)
        {
            string validation = ValidatePhrasesForTesting(phrases);
            if (validation != null)
            {
                throw new InvalidOperationException(validation);
            }

            StringBuilder json = new StringBuilder();
            json.Append("{\"title\":\"通用告警\",\"key\":1");
            for (int i = 0; i < phrases.Length; i++)
            {
                json.Append(",\"");
                json.Append(i.ToString(CultureInfo.InvariantCulture));
                json.Append("\":\"");
                json.Append(JsonEscape(phrases[i].Trim()));
                json.Append("\"");
            }
            json.Append("}");
            return json.ToString();
        }

        public static string[] ReorderPhrasesForTesting(string[] phrases, int sourceIndex, int targetIndex)
        {
            if (phrases == null)
            {
                throw new ArgumentNullException("phrases");
            }
            if (sourceIndex < 0 || sourceIndex >= phrases.Length)
            {
                throw new ArgumentOutOfRangeException("sourceIndex");
            }
            if (targetIndex < 0 || targetIndex >= phrases.Length)
            {
                throw new ArgumentOutOfRangeException("targetIndex");
            }

            string[] result = (string[])phrases.Clone();
            if (sourceIndex == targetIndex)
            {
                return result;
            }

            string moved = result[sourceIndex];
            if (sourceIndex < targetIndex)
            {
                for (int i = sourceIndex; i < targetIndex; i++)
                {
                    result[i] = result[i + 1];
                }
            }
            else
            {
                for (int i = sourceIndex; i > targetIndex; i--)
                {
                    result[i] = result[i - 1];
                }
            }
            result[targetIndex] = moved;
            return result;
        }

        public static PhrasePersistenceResult SavePhrasesFileForTesting(string path, string[] phrases)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return PhrasePersistenceResult.Failure(path, new ArgumentException("保存路径不能为空。", "path"));
            }
            if (phrases == null || phrases.Length != 10)
            {
                return PhrasePersistenceResult.Failure(path, new InvalidOperationException("必须正好提供 10 条喊话才能保存。 "));
            }
            return PhrasePlanStore.TrySaveDraft(path, phrases);
        }

        public static string ApplyAudienceForTesting(string phrase, bool allAudience)
        {
            string value = phrase == null ? string.Empty : phrase.TrimStart();
            bool hasAllPrefix = HasAllPrefix(value);
            if (allAudience)
            {
                if (hasAllPrefix)
                {
                    return value;
                }
                if (value.Length + AllAudiencePrefixLength > MaxPhraseLength)
                {
                    throw new InvalidOperationException("加上 /all 后会超过 " + MaxPhraseLength.ToString(CultureInfo.InvariantCulture) + " 个字符，请先缩短内容。");
                }
                return "/all " + value;
            }

            return hasAllPrefix ? value.Substring(4).TrimStart() : value;
        }

        public static bool IsAllAudienceForTesting(string phrase)
        {
            return HasAllPrefix(phrase == null ? string.Empty : phrase.TrimStart());
        }

        public static string[] ApplyAudienceToAllForTesting(string[] phrases, bool allAudience)
        {
            if (phrases == null || phrases.Length != 10)
            {
                throw new InvalidOperationException("必须正好提供 10 条喊话。");
            }
            string[] result = new string[phrases.Length];
            for (int i = 0; i < phrases.Length; i++)
            {
                result[i] = ApplyAudienceForTesting(phrases[i], allAudience);
            }
            return result;
        }

        public static string GetLocalPhraseFileForTesting(string documentsDirectory)
        {
            if (string.IsNullOrWhiteSpace(documentsDirectory))
            {
                throw new ArgumentException("文档目录不能为空。", "documentsDirectory");
            }
            return Path.Combine(documentsDirectory, "WeGame喊话自定义工具", "喊话内容.txt");
        }

        public static string GetToolDirectoryForTesting(string documentsDirectory)
        {
            if (string.IsNullOrWhiteSpace(documentsDirectory))
            {
                throw new ArgumentException("文档目录不能为空。", "documentsDirectory");
            }
            return Path.Combine(documentsDirectory, "WeGame喊话自定义工具");
        }

        public static string ApplyToCurrentWeGame(Action<string> report)
        {
            return ApplyToCurrentWeGame(report, delegate { });
        }

        public static string ApplyToCurrentWeGame(Action<string> report, Action<int, string> progress)
        {
            return ApplyToCurrentWeGameCore(null, report, progress);
        }

        public static string ApplyToCurrentWeGame(string[] phrases, Action<string> report, Action<int, string> progress)
        {
            return ApplyToCurrentWeGame(phrases, null, report, progress);
        }

        public static string ApplyToCurrentWeGame(string[] phrases, string verifiedWeGameExecutablePath, Action<string> report, Action<int, string> progress)
        {
            ReportProgress(progress, 2, "检查喊话内容安全");
            string validation = ValidatePhrasesForTesting(phrases);
            if (validation != null)
            {
                throw new InvalidOperationException(validation);
            }
            string weGameValidation = ValidatePhrasesForWeGameForTesting(phrases);
            if (weGameValidation != null)
            {
                throw new InvalidOperationException(weGameValidation);
            }
            SafetyFinding finding = SafetyTextPolicy.CheckAllForTesting(phrases);
            if (finding != null)
            {
                throw new InvalidOperationException("第 " + finding.LineNumber.ToString(CultureInfo.InvariantCulture) + " 条未通过本地安全检查：" + finding.Category + "。");
            }
            if (report != null)
            {
                report("喊话内容已通过本地安全检查。");
            }
            return ApplyToCurrentWeGameCore(verifiedWeGameExecutablePath, report, progress);
        }

        public static CacheInspectionResult InspectCurrentWeGame(string verifiedWeGameExecutablePath, Action<string> report)
        {
            CacheInspectionResult result = new CacheInspectionResult
            {
                Message = "尚未完成检查。",
                PageResourceId = "未知",
                PatchVersion = "未知"
            };
            try
            {
                WeGameStatus detected = string.IsNullOrWhiteSpace(verifiedWeGameExecutablePath)
                    ? WeGameDetector.Detect()
                    : WeGameDetector.DetectFromExecutablePath(verifiedWeGameExecutablePath);
                result.WeGame = detected;
                int compatibility = ToolCompatibility.Evaluate(detected);
                result.CompatibilityKnown = compatibility == 1;
                if (compatibility == 0)
                {
                    result.Message = "无法确认 WeGame 或 WeGame 助手版本，已停止修改。";
                    return result;
                }

                string weGameRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tencent", "WeGame");
                if (!Directory.Exists(weGameRoot))
                {
                    result.Message = "没有找到 WeGame 用户缓存目录：" + weGameRoot;
                    return result;
                }

                CacheScanDiagnostics scan = new CacheScanDiagnostics();
                bool requireSplitV675 = ToolCompatibility.RequiresSplitSettingPage(detected.Version);
                List<CacheCandidate> candidates = FilterCandidatesByGeneration(FindCandidates(weGameRoot, report, scan), requireSplitV675);
                result.CandidateCount = candidates.Count;
                if (candidates.Count == 0)
                {
                    if (compatibility < 0)
                    {
                        result.Message = scan.SettingPageCount == 0
                            ? ("检测到新版客户端（WeGame " + detected.Version + "），请先在 WeGame 打开一次「英雄联盟 → 辅助设置 → 其他辅助」生成缓存，工具将自动尝试特征强行兼容。")
                            : ToolCompatibility.BuildAlertMessage(detected);
                        return result;
                    }
                    result.Message = requireSplitV675 && scan.LegacySingleBundlePageCount > 0 && scan.SplitV675PageCount == 0
                        ? BuildLegacyOnlyCacheOnModernWeGameReport(detected.Version, scan)
                        : BuildNoCompatibleCacheReport(scan);
                    return result;
                }
                DateTime relevantNewestWrite = requireSplitV675
                    ? (scan.NewestSplitSettingPageFileWriteTime > DateTime.MinValue
                        ? scan.NewestSplitSettingPageFileWriteTime
                        : candidates.Max(c => c.FileWriteTime))
                    : scan.NewestSettingPageFileWriteTime;
                int selectedIndex = SelectCurrentCacheCandidateIndexForTesting(
                    candidates.Select(c => c.FileWriteTime).ToArray(),
                    relevantNewestWrite);
                if (selectedIndex < 0)
                {
                    result.Message = BuildStaleCacheReport(candidates.Count, scan.NewestSettingPageFileWriteTime);
                    return result;
                }

                CacheCandidate selected = candidates[selectedIndex];
                if (compatibility < 0)
                {
                    result.CompatibilityKnown = true;
                    result.ForceCompatible = true;
                }
                result.Completed = true;
                result.CandidateFound = true;
                result.CandidatePath = selected.Path;
                result.CandidateWriteTimeUtc = selected.FileWriteTime;
                result.PatchPresent = IsFullyPatched(selected.Source);
                result.PatchVersion = result.PatchPresent ? "协议V4" : "缺失";
                result.PageResourceId = ComputeSourceSha256(selected.Source);
                result.Message = result.ForceCompatible
                    ? (result.PatchPresent
                        ? "已启用特征强行兼容：当前喊话设置页补丁特征完整。"
                        : "已启用特征强行兼容：已识别新版喊话设置页，可直接安装补丁。")
                    : (result.PatchPresent
                        ? "已找到当前喊话设置页，补丁特征完整。"
                        : "已找到当前喊话设置页，但未发现兼容补丁。");
                if (report != null)
                {
                    report("只读检查完成：当前缓存=" + selected.Path + "，补丁=" + result.PatchVersion + "。 ");
                }
                return result;
            }
            catch (Exception ex)
            {
                result.Message = "只读检查失败：" + ex.Message;
                return result;
            }
        }

        private static string ComputeSourceSha256(string source)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(Encoding.UTF8.GetBytes(source ?? string.Empty));
                StringBuilder result = new StringBuilder(digest.Length * 2);
                for (int i = 0; i < digest.Length; i++)
                {
                    result.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
                }
                return result.ToString();
            }
        }

        private static string ApplyToCurrentWeGameCore(string verifiedWeGameExecutablePath, Action<string> report, Action<int, string> progress)
        {
            if (report == null) report = delegate { };
            ReportProgress(progress, 5, "检查 WeGame 运行状态");
            if (Process.GetProcessesByName("wegame").Length > 0)
            {
                throw new InvalidOperationException("请先从系统托盘彻底退出 WeGame，再点击应用。工具本身可以继续保持运行。");
            }
            WeGameProcessController.EnsureRuntimeProcessesIdle();

            ReportProgress(progress, 10, "定位 WeGame 版本");
            WeGameStatus detected;
            if (string.IsNullOrWhiteSpace(verifiedWeGameExecutablePath))
            {
                detected = WeGameDetector.Detect();
                if (report != null)
                {
                    report("未收到关闭前路径，使用安装信息重新定位 WeGame。");
                }
            }
            else
            {
                detected = WeGameDetector.DetectFromExecutablePath(verifiedWeGameExecutablePath);
                if (report != null)
                {
                    report("沿用关闭前已确认的 WeGame 路径：" + detected.ExecutablePath);
                }
            }
            if (report != null)
            {
                report("WeGame版本：" + detected.Version + "，位置：" + (detected.ExecutablePath ?? "未找到"));
                report("WeGame助手版本：" + detected.AssistantVersion + "，位置：" + (detected.AssistantExecutablePath ?? "未找到"));
            }
            int staticCompatibility = ToolCompatibility.Evaluate(detected);
            if (staticCompatibility == 0)
            {
                ToolCompatibility.EnsureSupported(detected);
            }
            else if (staticCompatibility < 0 && report != null)
            {
                report("检测到未登记的新版客户端（WeGame " + detected.Version + " / 助手 " + detected.AssistantVersion + "），正在执行语义特征强行兼容校验…");
            }

            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string weGameRoot = Path.Combine(appData, "Tencent", "WeGame");
            if (!Directory.Exists(weGameRoot))
            {
                throw new DirectoryNotFoundException("没有找到 WeGame 用户缓存目录：" + weGameRoot);
            }
            if (report != null)
            {
                report("WeGame缓存根目录：" + weGameRoot);
            }

            ReportProgress(progress, 20, "扫描 WeGame 缓存");
            CacheScanDiagnostics scan = new CacheScanDiagnostics();
            bool requireSplitV675 = ToolCompatibility.RequiresSplitSettingPage(detected.Version);
            List<CacheCandidate> candidates = FilterCandidatesByGeneration(FindCandidates(weGameRoot, report, scan), requireSplitV675);
            if (report != null)
            {
                report("缓存扫描完成：当前代兼容候选=" + candidates.Count.ToString(CultureInfo.InvariantCulture)
                    + "，可读取页面文件=" + scan.ReadableGzipFileCount.ToString(CultureInfo.InvariantCulture)
                    + "，新版页面数=" + scan.SplitV675PageCount.ToString(CultureInfo.InvariantCulture)
                    + "，旧版页面数=" + scan.LegacySingleBundlePageCount.ToString(CultureInfo.InvariantCulture)
                    + "，最新喊话设置页文件时间=" + (scan.NewestSettingPageFileWriteTime == DateTime.MinValue
                        ? "未发现"
                        : scan.NewestSettingPageFileWriteTime.ToString("O", CultureInfo.InvariantCulture)) + "。");
            }
            if (candidates.Count == 0)
            {
                if (staticCompatibility < 0 && scan.SettingPageCount > 0)
                {
                    throw new InvalidOperationException(ToolCompatibility.BuildAlertMessage(detected));
                }
                string diagnosis = requireSplitV675 && scan.LegacySingleBundlePageCount > 0 && scan.SplitV675PageCount == 0
                    ? BuildLegacyOnlyCacheOnModernWeGameReport(detected.Version, scan)
                    : BuildNoCompatibleCacheReport(scan);
                throw new CompatibilityDiagnosisException(diagnosis);
            }
            if (staticCompatibility < 0 && report != null)
            {
                report("语义特征强行兼容校验通过：已锁定兼容页面候选，允许安全注入缓存补丁。");
            }

            DateTime relevantNewestWrite = requireSplitV675
                ? (scan.NewestSplitSettingPageFileWriteTime > DateTime.MinValue
                    ? scan.NewestSplitSettingPageFileWriteTime
                    : candidates.Max(c => c.FileWriteTime))
                : scan.NewestSettingPageFileWriteTime;
            int selectedIndex = SelectCurrentCacheCandidateIndexForTesting(
                candidates.Select(c => c.FileWriteTime).ToArray(),
                relevantNewestWrite);
            if (selectedIndex < 0)
            {
                throw new CompatibilityDiagnosisException(BuildStaleCacheReport(candidates.Count, relevantNewestWrite));
            }

            List<CacheCandidate> targetsToPatch = SelectLatestCandidatesPerCacheDirectory(candidates, selectedIndex);
            CacheCandidate primarySelected = candidates[selectedIndex];
            report("选中当前主缓存：" + primarySelected.Path + (targetsToPatch.Count > 1 ? "（共 " + targetsToPatch.Count + " 个活跃缓存目录将同步更新）" : string.Empty));
            ReportProgress(progress, 35, "生成补丁");

            string sevenZip = StartupGuard.ResolveSevenZipExecutable();
            bool anyWritten = false;
            foreach (CacheCandidate target in targetsToPatch)
            {
                bool isPrimaryTarget = string.Equals(target.Path, primarySelected.Path, StringComparison.OrdinalIgnoreCase);
                try
                {
                    string patched = PatchSourceForTesting(target.Source);
                    if (patched == target.Source && IsFullyPatched(target.Source))
                    {
                        report("缓存已包含最新工具同步补丁，无需重复写入：" + target.Path);
                        continue;
                    }
                    string sevenZipDll = Path.Combine(Path.GetDirectoryName(sevenZip) ?? string.Empty, "7z.dll");
                    if (!File.Exists(sevenZip) || !File.Exists(sevenZipDll))
                    {
                        throw new FileNotFoundException("工具运行组件不完整，缺少 runtime\\7z.exe 或 7z.dll。", sevenZip);
                    }

                    WeGameProcessController.WaitForFileWritable(target.Path, 5000);
                    string runDirectory = Path.Combine(Path.GetTempPath(), "WeGameShoutTool", Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(runDirectory);
                    try
                    {
                        ReportProgress(progress, 55, "压缩并匹配缓存长度");
                        string candidateGzip = BuildExactLengthGzip(patched, new FileInfo(target.Path).Length, sevenZip, runDirectory, report);
                        VerifyGzip(candidateGzip, true);
                        ReportProgress(progress, 70, "压缩验证通过");

                        string backup = BuildExternalCacheBackupPath(target.Path);
                        string expectedOriginalHash = CacheRecovery.ComputeSha256(target.Path);
                        report("准备备份并写入：" + target.Path);
                        ReportProgress(progress, 82, "准备备份原缓存");
                        ReportProgress(progress, 90, "写入并回读验证");
                        WeGameProcessController.EnsureRuntimeProcessesIdle();
                        CacheRecoveryResult recovery = CacheRecovery.ReplaceWithVerification(
                            target.Path,
                            candidateGzip,
                            backup,
                            expectedOriginalHash,
                            true,
                            delegate(string path)
                            {
                                string actual = ReadGzipText(path);
                                return IsFullyPatched(actual) && new FileInfo(path).Length == new FileInfo(backup).Length;
                            });
                        if (recovery.Outcome != CacheRecoveryOutcome.WrittenAndVerified)
                        {
                            report("缓存写入结果：" + recovery.Outcome + "，目标=" + target.Path + "，备份=" + backup
                                + "，原始错误=" + (recovery.OriginalError ?? "无")
                                + "，恢复错误=" + (recovery.RecoveryError ?? "无") + "。");
                            throw new CacheRecoveryException(recovery);
                        }
                        anyWritten = true;
                        report("已备份至工具目录：" + backup);
                        PruneOldCacheBackups(Path.GetDirectoryName(backup), 10);
                    }
                    finally
                    {
                        try
                        {
                            if (Directory.Exists(runDirectory))
                            {
                                Directory.Delete(runDirectory, true);
                            }
                        }
                        catch
                        {
                        }
                    }
                }
                catch (Exception subTargetEx)
                {
                    if (isPrimaryTarget)
                    {
                        throw;
                    }
                    report("次要历史缓存目录更新已跳过（不影响当前主活跃缓存）：" + target.Path + "，原因=" + subTargetEx.Message);
                }
            }

            if (!anyWritten)
            {
                report("当前活跃缓存均已包含最新同步补丁，无需重复写入。");
                ReportProgress(progress, 100, "当前版本已经应用");
                return primarySelected.Path;
            }

            report("应用完成。缓存长度和补丁特征验证通过。");
            ReportProgress(progress, 100, "应用完成");
            return primarySelected.Path;
        }

        public static int SelectCurrentCacheCandidateIndexForTesting(
            DateTime[] candidateFileWriteTimes,
            DateTime newestSettingPageFileWriteTime)
        {
            if (candidateFileWriteTimes == null)
            {
                throw new ArgumentException("缓存候选时间必须一一对应。");
            }

            int selectedIndex = -1;
            for (int i = 0; i < candidateFileWriteTimes.Length; i++)
            {
                if (candidateFileWriteTimes[i] < newestSettingPageFileWriteTime)
                {
                    continue;
                }
                if (selectedIndex < 0
                    || candidateFileWriteTimes[i] > candidateFileWriteTimes[selectedIndex])
                {
                    selectedIndex = i;
                }
            }
            return selectedIndex;
        }

        private sealed class CachedScanEntry
        {
            public long Length;
            public DateTime LastWriteUtc;
            public bool IsReadableGzip;
            public bool IsSettingPage;
            public bool IsSplitV675;
            public bool HasSaveInterface;
            public string Source;
        }

        private static readonly object ScanCacheLock = new object();
        private static readonly Dictionary<string, CachedScanEntry> ScanMemo = new Dictionary<string, CachedScanEntry>(StringComparer.OrdinalIgnoreCase);

        private static List<CacheCandidate> FindCandidates(string root, Action<string> report, CacheScanDiagnostics scan)
        {
            List<CacheCandidate> result = new List<CacheCandidate>();
            List<string> filePaths = new List<string>();
            List<string> fileDirs = new List<string>();
            foreach (string qbcore in SafeGetDirectories(root, "qbcore*"))
            {
                string cacheRoot = Path.Combine(qbcore, "cache");
                if (!Directory.Exists(cacheRoot))
                {
                    continue;
                }
                foreach (string browserCache in SafeGetDirectories(cacheRoot, "qbcore_cache_browser.exe_*"))
                {
                    scan.BrowserCacheDirectoryCount++;
                    string data = Path.Combine(browserCache, "Cache", "Cache_Data");
                    if (!Directory.Exists(data))
                    {
                        continue;
                    }
                    scan.CacheDataDirectoryCount++;
                    foreach (string file in SafeGetFiles(data, "f_*"))
                    {
                        if (!Regex.IsMatch(Path.GetFileName(file), "^f_[0-9a-fA-F]+$"))
                        {
                            continue;
                        }
                        filePaths.Add(file);
                        fileDirs.Add(data);
                    }
                }
            }

            object aggLock = new object();
            int maxParallel = Math.Max(1, Math.Min(4, Environment.ProcessorCount));
            System.Threading.Tasks.Parallel.For(
                0,
                filePaths.Count,
                new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = maxParallel },
                delegate(int idx)
                {
                    string file = filePaths[idx];
                    string data = fileDirs[idx];
                    FileInfo info;
                    try
                    {
                        info = new FileInfo(file);
                        if (!info.Exists || info.Length < 1024 || info.Length > 10 * 1024 * 1024)
                        {
                            return;
                        }
                    }
                    catch (IOException)
                    {
                        lock (aggLock) { scan.LockedFileCount++; }
                        return;
                    }
                    catch (UnauthorizedAccessException)
                    {
                        lock (aggLock) { scan.LockedFileCount++; }
                        return;
                    }

                    long len = info.Length;
                    DateTime mtime = info.LastWriteTimeUtc;
                    CachedScanEntry entry = null;
                    lock (ScanCacheLock)
                    {
                        CachedScanEntry cached;
                        if (ScanMemo.TryGetValue(file, out cached) && cached.Length == len && cached.LastWriteUtc == mtime)
                        {
                            entry = cached;
                        }
                    }

                    if (entry == null)
                    {
                        try
                        {
                            if (!HasGzipHeader(file))
                            {
                                lock (ScanCacheLock)
                                {
                                    ScanMemo[file] = new CachedScanEntry { Length = len, LastWriteUtc = mtime, IsReadableGzip = false };
                                }
                                return;
                            }
                            string source = ReadGzipText(file);
                            bool isSettingPage = IsSettingPageSource(source);
                            bool isSplitV675 = IsModernSplitSettingPage(source)
                                || source.Contains(V675OldSave)
                                || source.Contains(V675NewSave);
                            bool hasSaveInterface = source.Contains(OldSave)
                                || source.Contains(NewSave)
                                || source.Contains(CurrentOldSave)
                                || source.Contains(CurrentNewSave)
                                || source.Contains(V675OldSave)
                                || source.Contains(V675NewSave)
                                || (isSplitV675 && CanPatchModernSplitBundle(source));
                            entry = new CachedScanEntry
                            {
                                Length = len,
                                LastWriteUtc = mtime,
                                IsReadableGzip = true,
                                IsSettingPage = isSettingPage,
                                IsSplitV675 = isSplitV675,
                                HasSaveInterface = hasSaveInterface,
                                // Only retain full JS source in memo for relevant setting pages to keep memory tiny
                                Source = (isSettingPage && hasSaveInterface) ? source : null
                            };
                            lock (ScanCacheLock)
                            {
                                if (ScanMemo.Count > 2048) ScanMemo.Clear();
                                ScanMemo[file] = entry;
                            }
                        }
                        catch (InvalidDataException)
                        {
                            return;
                        }
                        catch (UnauthorizedAccessException)
                        {
                            lock (aggLock) { scan.LockedFileCount++; }
                            return;
                        }
                        catch (IOException)
                        {
                            lock (aggLock) { scan.LockedFileCount++; }
                            return;
                        }
                    }

                    if (!entry.IsReadableGzip) return;

                    string resolvedSource = null;
                    if (entry.IsSettingPage && entry.HasSaveInterface)
                    {
                        try
                        {
                            resolvedSource = entry.Source ?? ReadGzipText(file);
                        }
                        catch
                        {
                            lock (aggLock) { scan.LockedFileCount++; }
                            return;
                        }
                    }

                    lock (aggLock)
                    {
                        scan.ReadableGzipFileCount++;
                        if (entry.IsSettingPage)
                        {
                            scan.SettingPageCount++;
                            if (entry.IsSplitV675)
                            {
                                scan.SplitV675PageCount++;
                                if (mtime > scan.NewestSplitSettingPageFileWriteTime) scan.NewestSplitSettingPageFileWriteTime = mtime;
                            }
                            else
                            {
                                scan.LegacySingleBundlePageCount++;
                            }
                            if (mtime > scan.NewestSettingPageFileWriteTime) scan.NewestSettingPageFileWriteTime = mtime;
                        }
                        if (entry.HasSaveInterface) scan.SaveInterfaceCount++;
                        if (entry.IsSettingPage && entry.HasSaveInterface && resolvedSource != null)
                        {
                            result.Add(new CacheCandidate
                            {
                                Path = file,
                                CacheDirectory = data,
                                IsSplitV675 = entry.IsSplitV675,
                                Source = resolvedSource,
                                FileWriteTime = mtime
                            });
                        }
                    }
                });

            result.Sort((a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
            if (report != null)
            {
                for (int i = 0; i < result.Count; i++)
                {
                    report("发现兼容缓存：" + result[i].Path);
                }
            }
            return result;
        }

        public static string BuildNoCompatibleCacheReportForTesting(
            int browserCacheDirectoryCount,
            int readableGzipFileCount,
            int settingPageCount,
            int saveInterfaceCount,
            int lockedFileCount)
        {
            CacheScanDiagnostics scan = new CacheScanDiagnostics
            {
                BrowserCacheDirectoryCount = browserCacheDirectoryCount,
                ReadableGzipFileCount = readableGzipFileCount,
                SettingPageCount = settingPageCount,
                SaveInterfaceCount = saveInterfaceCount,
                LockedFileCount = lockedFileCount
            };
            return BuildNoCompatibleCacheReport(scan);
        }

        public static DateTime FindNewestSettingPageWriteTimeForTesting(string root)
        {
            CacheScanDiagnostics scan = new CacheScanDiagnostics();
            FindCandidates(root, delegate(string message) { }, scan);
            return scan.NewestSettingPageFileWriteTime;
        }

        private static List<CacheCandidate> FilterCandidatesByGeneration(List<CacheCandidate> all, bool requireSplitV675)
        {
            if (all == null || !requireSplitV675)
            {
                return all ?? new List<CacheCandidate>();
            }
            return all.Where(c => c.IsSplitV675).ToList();
        }

        private static List<CacheCandidate> SelectLatestCandidatesPerCacheDirectory(List<CacheCandidate> candidates, int primaryIndex)
        {
            List<CacheCandidate> selected = new List<CacheCandidate>();
            if (candidates == null || primaryIndex < 0 || primaryIndex >= candidates.Count)
            {
                return selected;
            }
            CacheCandidate primary = candidates[primaryIndex];
            selected.Add(primary);
            foreach (IGrouping<string, CacheCandidate> group in candidates.GroupBy(c => c.CacheDirectory ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            {
                CacheCandidate newestInDir = group.OrderByDescending(c => c.FileWriteTime).First();
                if (!string.Equals(newestInDir.Path, primary.Path, StringComparison.OrdinalIgnoreCase)
                    && newestInDir.IsSplitV675 == primary.IsSplitV675)
                {
                    selected.Add(newestInDir);
                }
            }
            return selected;
        }

        private static string BuildExternalCacheBackupPath(string targetCacheFilePath)
        {
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string backupRoot = Path.Combine(GetToolDirectoryForTesting(documents), "cache-backups");
            Directory.CreateDirectory(backupRoot);
            string browserDirName = "cache";
            try
            {
                DirectoryInfo cacheDataDir = Directory.GetParent(targetCacheFilePath);
                DirectoryInfo cacheDir = cacheDataDir == null ? null : cacheDataDir.Parent;
                DirectoryInfo browserDir = cacheDir == null ? null : cacheDir.Parent;
                if (browserDir != null && !string.IsNullOrWhiteSpace(browserDir.Name))
                {
                    browserDirName = browserDir.Name;
                }
            }
            catch
            {
            }
            string fileName = Path.GetFileName(targetCacheFilePath);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string backupPath = Path.Combine(backupRoot, browserDirName + "_" + fileName + "_" + stamp + ".bak");
            if (File.Exists(backupPath))
            {
                backupPath = Path.Combine(backupRoot, browserDirName + "_" + fileName + "_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".bak");
            }
            return backupPath;
        }

        private static void PruneOldCacheBackups(string backupDirectory, int keepLatestCount)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(backupDirectory) || !Directory.Exists(backupDirectory))
                {
                    return;
                }
                FileInfo[] backups = new DirectoryInfo(backupDirectory)
                    .GetFiles("*.bak", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .ToArray();
                for (int i = Math.Max(1, keepLatestCount); i < backups.Length; i++)
                {
                    try
                    {
                        backups[i].Delete();
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        private static string BuildLegacyOnlyCacheOnModernWeGameReport(string weGameVersion, CacheScanDiagnostics scan)
        {
            return "本次没有修改 WeGame 缓存。\r\n\r\n"
                + "直接原因：当前客户端为新版 WeGame（" + (weGameVersion ?? "6.7+") + "），磁盘中仅发现旧版遗留的辅助设置缓存（"
                + scan.LegacySingleBundlePageCount.ToString(CultureInfo.InvariantCulture)
                + " 个），尚未生成新版辅助设置页面缓存。为避免出现“提示成功但实际未生效”，工具已停止写入旧缓存。\r\n\r\n"
                + "现在怎么做：\r\n"
                + "1. 先打开 WeGame，在客户端内进入 英雄联盟 → 辅助设置 → 其他辅助（停留 2 秒让新版页面缓存落地，不要启动游戏）。\r\n"
                + "2. 再回到本工具直接点击②安装强力覆盖（工具会自动关闭并重开 WeGame）。\r\n";
        }

        private static string BuildNoCompatibleCacheReport(CacheScanDiagnostics scan)
        {
            StringBuilder report = new StringBuilder();
            report.Append("本次没有修改 WeGame 缓存。\r\n\r\n");
            if (scan.SettingPageCount > 0 && scan.SaveInterfaceCount == 0)
            {
                report.Append("直接原因：已识别到喊话设置页面，但没有识别到当前版本的保存接口，工具已停止写入，避免修改无关页面。\r\n\r\n");
            }
            else
            {
                report.Append("直接原因：没有识别到当前版本的喊话设置页面，工具已停止写入，避免修改无关页面。\r\n\r\n");
            }
            report.Append("本次检查：浏览器缓存 ");
            report.Append(scan.BrowserCacheDirectoryCount.ToString(CultureInfo.InvariantCulture));
            report.Append(" 个；可读取页面文件 ");
            report.Append(scan.ReadableGzipFileCount.ToString(CultureInfo.InvariantCulture));
            report.Append(" 个；识别到喊话设置页 ");
            report.Append(scan.SettingPageCount.ToString(CultureInfo.InvariantCulture));
            report.Append(" 个；识别到可用保存结构 ");
            report.Append(scan.SaveInterfaceCount.ToString(CultureInfo.InvariantCulture));
            report.Append(" 个。\r\n");
            if (scan.LockedFileCount > 0)
            {
                report.Append("另有 ");
                report.Append(scan.LockedFileCount.ToString(CultureInfo.InvariantCulture));
                report.Append(" 个缓存文件仍被占用，未读取也未修改。\r\n");
            }
            report.Append("\r\n可能原因：\r\n");
            if (scan.BrowserCacheDirectoryCount == 0 || scan.ReadableGzipFileCount == 0)
            {
                report.Append("1. 当前电脑尚未生成 WeGame 浏览器页面缓存。\r\n");
            }
            else if (scan.SettingPageCount == 0)
            {
                report.Append("1. 尚未打开过当前 WeGame 的英雄联盟辅助设置页面，或 WeGame 已更新了该页面资源。\r\n");
            }
            else
            {
                report.Append("1. 已找到喊话设置页，但保存接口结构已变化，较可能是 WeGame 页面资源热更新。\r\n");
            }
            report.Append("\r\n现在怎么做：\r\n");
            report.Append("1. 先打开 WeGame，在客户端内进入 英雄联盟 → 辅助设置 → 其他辅助，不要启动游戏。\r\n");
            report.Append("2. 从系统托盘退出 WeGame 后，再点击②重试。\r\n");
            report.Append("3. 如果仍出现本报告，请点击“导出诊断报告”并联系作者；不要反复强制应用，也不要手动修改缓存文件。\r\n");
            return report.ToString();
        }

        private static string BuildStaleCacheReport(int compatibleCandidateCount, DateTime newestSettingPageFileWriteTime)
        {
            return "本次没有修改 WeGame 缓存。\r\n\r\n"
                + "直接原因：找到 " + compatibleCandidateCount.ToString(CultureInfo.InvariantCulture)
                + " 个兼容喊话页面，但存在更新的喊话设置页面（页面缓存时间："
                + newestSettingPageFileWriteTime.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                + "）。工具不会把补丁写进旧页面，避免出现“显示成功但游戏无效”。\r\n\r\n"
                + "现在怎么做：\r\n"
                + "1. 打开 WeGame，在客户端内进入 英雄联盟 → 辅助设置 → 其他辅助，不要启动游戏。\r\n"
                + "2. 从系统托盘退出 WeGame 后，再点击②重试。\r\n"
                + "3. 如果仍出现本报告，请点击“导出诊断报告”并联系作者；不要强制套用旧缓存。\r\n";
        }

        public static bool IsSettingPageSourceForTesting(string source)
        {
            return IsSettingPageSource(source);
        }

        private static bool IsSettingPageSource(string source)
        {
            return !string.IsNullOrEmpty(source)
                && (source.Contains("_plugin-vue_export-helper")
                    || (source.Contains("SetShoutMessage") && source.Contains("GetShoutMessage")))
                && source.Contains("shout_message")
                && source.Contains("__name:\"others\"")
                && source.Contains("一键喊话");
        }

        private static string BuildExactLengthGzip(string source, long targetLength, string sevenZip, string runDirectory, Action<string> report)
        {
            if (report == null) report = delegate { };
            string baseSource = Regex.Replace(source, "(?:\\r?\\n)?/\\*CACHEPAD:.*?\\*/\\s*$", string.Empty, RegexOptions.Singleline);
            string[] entropySalts = new string[] { "wegame-shout-tool", "wegame-shout-tool-b" };
            string entropy = entropySalts[0];
            string payload = Path.Combine(runDirectory, "payload.js");
            int attempt = 0;

            Func<int, bool, CompressionCandidate> measure = delegate(int padLength, bool useWhitespacePadding)
            {
                attempt++;
                string text = baseSource;
                if (padLength > 0)
                {
                    text += useWhitespacePadding
                        ? new string(' ', padLength)
                        : "\n/*CACHEPAD:" + entropy.Substring(0, padLength) + "*/";
                }
                File.WriteAllText(payload, text, new UTF8Encoding(false));
                string name = "candidate-" + attempt.ToString("D4", CultureInfo.InvariantCulture) + "-pad-" + padLength.ToString(CultureInfo.InvariantCulture) + ".gz";
                string output = Path.Combine(runDirectory, name);
                RunSevenZip(sevenZip, runDirectory, name);
                StripGzipFileNameIfPresent(output);
                return new CompressionCandidate { Path = output, Length = new FileInfo(output).Length, PadLength = padLength };
            };

            CompressionCandidate baseline = measure(0, false);
            if (baseline.Length > targetLength)
            {
                for (int reclaimLevel = 1; reclaimLevel <= 3 && baseline.Length > targetLength; reclaimLevel++)
                {
                    string reclaimed = TryReclaimSafeJsHeadroom(baseSource, reclaimLevel);
                    if (!string.Equals(reclaimed, baseSource, StringComparison.Ordinal) && IsFullyPatched(reclaimed))
                    {
                        baseSource = reclaimed;
                        baseline = measure(0, false);
                        report("已启动第 " + reclaimLevel.ToString(CultureInfo.InvariantCulture) + " 级无损字节回收：当前压缩体积=" + baseline.Length.ToString(CultureInfo.InvariantCulture) + "/" + targetLength.ToString(CultureInfo.InvariantCulture) + " 字节。");
                    }
                }
            }
            if (baseline.Length > targetLength)
            {
                throw new InvalidOperationException("当前版本的缓存压缩空间不足，工具为避免损坏已停止。目标 " + targetLength + " 字节，候选 " + baseline.Length + " 字节。");
            }
            if (baseline.Length == targetLength)
            {
                return baseline.Path;
            }

            long sizeGap = targetLength - baseline.Length;
            if (sizeGap == 1)
            {
                string fcommentOutput = Path.Combine(runDirectory, "candidate-fcomment-exact.gz");
                if (TryBuildSingleByteCommentGzip(baseline.Path, fcommentOutput))
                {
                    report("已使用 RFC 1952 FCOMMENT 单字节极速生成精确等长缓存：" + targetLength.ToString(CultureInfo.InvariantCulture) + " 字节（补齐 1 字节）。");
                    return fcommentOutput;
                }
            }
            // Fast path: RFC 1952 Gzip FEXTRA header exact padding — O(1), 1x 7z call, zero JS mutation
            if (sizeGap >= 2 && sizeGap <= 65535)
            {
                string fextraOutput = Path.Combine(runDirectory, "candidate-fextra-exact.gz");
                if (TryBuildFextraExactGzip(baseline.Path, fextraOutput, (int)sizeGap))
                {
                    report("已使用 RFC 1952 FEXTRA 极速生成精确等长缓存：" + targetLength.ToString(CultureInfo.InvariantCulture) + " 字节（仅 1 次压缩，补齐 " + sizeGap.ToString(CultureInfo.InvariantCulture) + " 字节）。");
                    return fextraOutput;
                }
            }

            if (sizeGap <= 32)
            {
                for (int spaces = 1; spaces <= 32; spaces++)
                {
                    CompressionCandidate whitespaceCandidate = measure(spaces, true);
                    if (whitespaceCandidate.Length == targetLength)
                    {
                        report("已使用无行为影响的尾随空格生成等长缓存候选：" + targetLength.ToString(CultureInfo.InvariantCulture) + " 字节。");
                        return whitespaceCandidate.Path;
                    }
                    if (whitespaceCandidate.Length > targetLength)
                    {
                        break;
                    }
                }
            }

            foreach (string salt in entropySalts)
            {
                entropy = BuildEntropy(20000, salt);
                HashSet<int> testedPads = new HashSet<int>();
                int low = 1;
                int high = 16000;
                testedPads.Add(high);
                CompressionCandidate highCandidate = measure(high, false);
                if (highCandidate.Length < targetLength)
                {
                    continue;
                }

                while (low < high)
                {
                    int mid = low + ((high - low) / 2);
                    testedPads.Add(mid);
                    CompressionCandidate current = measure(mid, false);
                    if (current.Length == targetLength)
                    {
                        report("已生成等长缓存候选：" + targetLength.ToString(CultureInfo.InvariantCulture) + " 字节。");
                        return current.Path;
                    }
                    if (current.Length < targetLength)
                    {
                        low = mid + 1;
                    }
                    else
                    {
                        high = mid;
                    }
                }

                for (int distance = 0; distance <= 192; distance++)
                {
                    int[] probes = distance == 0 ? new int[] { low } : new int[] { low - distance, low + distance };
                    foreach (int probe in probes)
                    {
                        if (probe < 0 || probe > entropy.Length || !testedPads.Add(probe))
                        {
                            continue;
                        }
                        CompressionCandidate current = measure(probe, false);
                        if (current.Length == targetLength)
                        {
                            report("已生成等长缓存候选：" + targetLength.ToString(CultureInfo.InvariantCulture) + " 字节。");
                            return current.Path;
                        }
                    }
                }
            }
            throw new InvalidOperationException("没有找到与原缓存完全等长的安全候选文件，已停止写入。");
        }

        private static void StripGzipFileNameIfPresent(string gzipPath)
        {
            // 7-Zip writes a 11-byte FNAME header ("payload.js\0") when compressing payload.js,
            // whereas Chromium HTTP cache entries omit FNAME (FLG=0x00). Stripping FNAME reclaims
            // 11 bytes of pure compression headroom while remaining 100% RFC 1952 valid.
            byte[] raw = File.ReadAllBytes(gzipPath);
            if (raw.Length < 20 || raw[0] != 0x1F || raw[1] != 0x8B || raw[2] != 8) return;
            byte flg = raw[3];
            // Only strip when FNAME (0x08) is set and no FEXTRA (0x04), FCOMMENT (0x10), or FHCRC (0x02) precedes/follows it
            if ((flg & 0x08) == 0 || (flg & 0x16) != 0) return;
            int nulIdx = Array.IndexOf<byte>(raw, 0, 10);
            if (nulIdx < 10 || nulIdx + 8 >= raw.Length) return;
            int nameBytes = (nulIdx - 10) + 1;
            byte[] stripped = new byte[raw.Length - nameBytes];
            Array.Copy(raw, 0, stripped, 0, 10);
            stripped[3] = (byte)(flg & ~0x08);
            Array.Copy(raw, nulIdx + 1, stripped, 10, raw.Length - (nulIdx + 1));
            File.WriteAllBytes(gzipPath, stripped);
        }

        public static string TryReclaimSafeJsHeadroomForTesting(string patchedSource, int level)
        {
            return TryReclaimSafeJsHeadroom(patchedSource, level);
        }

        private static string TryReclaimSafeJsHeadroom(string source, int level)
        {
            if (string.IsNullOrEmpty(source) || level <= 0)
            {
                return source;
            }
            string current = source;
            if (level >= 1)
            {
                // Strip /*! ... */ license banner comments safely outside string literals
                current = Regex.Replace(current, @"/\*![\s\S]*?\*/", string.Empty);
            }
            if (level >= 2)
            {
                // enumerable:false is already the ECMAScript specification default for Object.defineProperty
                current = current.Replace("\"__isScriptSetup\",{enumerable:!1,value:!0}", "\"__isScriptSetup\",{value:!0}");
            }
            if (level >= 3)
            {
                // Strip Vue DevTools __isScriptSetup metadata on all non-'others' SFC components while preserving the 'others' anchor
                int othersIdx = current.IndexOf("__name:\"others\"", StringComparison.Ordinal);
                int keepMarker = othersIdx >= 0 ? current.IndexOf("\"__isScriptSetup\"", othersIdx, StringComparison.Ordinal) : -1;
                current = Regex.Replace(
                    current,
                    @"return Object\.defineProperty\((?<v>[\w$]+),""__isScriptSetup"",\{[^\}]*\}\),\k<v>",
                    delegate(Match m)
                    {
                        if (keepMarker >= m.Index && keepMarker < m.Index + m.Length)
                        {
                            return m.Value;
                        }
                        return "return " + m.Groups["v"].Value;
                    });
            }
            return current;
        }

        private static bool TryBuildSingleByteCommentGzip(string baselinePath, string outputPath)
        {
            byte[] raw = File.ReadAllBytes(baselinePath);
            if (raw.Length < 18 || raw[0] != 0x1F || raw[1] != 0x8B || raw[2] != 8 || raw[3] != 0)
            {
                return false;
            }
            byte[] output = new byte[raw.Length + 1];
            Array.Copy(raw, 0, output, 0, 10);
            output[3] = 0x10; // FLG.FCOMMENT with empty NUL-terminated comment (exact +1 byte)
            output[10] = 0x00;
            Array.Copy(raw, 10, output, 11, raw.Length - 10);
            File.WriteAllBytes(outputPath, output);
            return new FileInfo(outputPath).Length == raw.Length + 1;
        }

        private static bool TryBuildFextraExactGzip(string baselinePath, string outputPath, int exactExtraBytes)
        {
            // RFC 1952 FEXTRA uses a 2-byte XLEN field + XLEN bytes of payload -> total overhead = 2 + XLEN
            int xlen = exactExtraBytes - 2;
            if (xlen < 0 || xlen > 65535)
            {
                return false;
            }
            try
            {
                byte[] original = File.ReadAllBytes(baselinePath);
                // Require standard 10-byte gzip header with no existing FEXTRA (0x04) or FHCRC (0x02) flags
                if (original.Length < 18 || original[0] != 0x1F || original[1] != 0x8B || original[2] != 8)
                {
                    return false;
                }
                byte flg = original[3];
                if ((flg & 0x04) != 0 || (flg & 0x02) != 0)
                {
                    return false;
                }
                byte[] result = new byte[original.Length + exactExtraBytes];
                Array.Copy(original, 0, result, 0, 10);
                result[3] = (byte)(flg | 0x04); // set FEXTRA bit
                result[10] = (byte)(xlen & 0xFF);
                result[11] = (byte)((xlen >> 8) & 0xFF);
                // Remaining xlen bytes [12 .. 12+xlen-1] are already zero-initialized by CLR
                Array.Copy(original, 10, result, 10 + exactExtraBytes, original.Length - 10);
                File.WriteAllBytes(outputPath, result);
                return new FileInfo(outputPath).Length == original.Length + exactExtraBytes;
            }
            catch
            {
                return false;
            }
        }

        private static string[] SafeGetDirectories(string path, string searchPattern)
        {
            try
            {
                return Directory.GetDirectories(path, searchPattern, SearchOption.TopDirectoryOnly);
            }
            catch (UnauthorizedAccessException) { return new string[0]; }
            catch (DirectoryNotFoundException) { return new string[0]; }
            catch (IOException) { return new string[0]; }
        }

        private static string[] SafeGetFiles(string path, string searchPattern)
        {
            try
            {
                return Directory.GetFiles(path, searchPattern, SearchOption.TopDirectoryOnly);
            }
            catch (UnauthorizedAccessException) { return new string[0]; }
            catch (DirectoryNotFoundException) { return new string[0]; }
            catch (IOException) { return new string[0]; }
        }

        private static void RunSevenZip(string sevenZip, string workingDirectory, string outputName)
        {
            ProcessStartInfo start = new ProcessStartInfo();
            start.FileName = sevenZip;
            start.WorkingDirectory = workingDirectory;
            start.Arguments = "a -tgzip -mx=9 -mfb=258 -mpass=15 -mmt=off \"" + outputName + "\" \"payload.js\" -y";
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            StringBuilder stdout = new StringBuilder();
            StringBuilder stderr = new StringBuilder();
            using (Process process = new Process { StartInfo = start })
            {
                process.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data != null) lock (stdout) { if (stdout.Length < 8192) stdout.AppendLine(e.Data); }
                };
                process.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (e.Data != null) lock (stderr) { if (stderr.Length < 8192) stderr.AppendLine(e.Data); }
                };
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                if (!process.WaitForExit(30000))
                {
                    try { process.Kill(); } catch { }
                    throw new TimeoutException("7-Zip 压缩超时（超过 30 秒），已终止进程。");
                }
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException("7-Zip 压缩失败：" + stdout.ToString() + stderr.ToString());
                }
            }
        }

        private static bool IsModernSplitSettingPage(string source)
        {
            return IsSettingPageSource(source)
                && source.Contains("@tencent/wegame-web-sdk")
                && source.Contains("\"GetShoutMessage\"")
                && source.Contains("\"SetShoutMessage\"");
        }

        private static bool CanPatchModernSplitBundle(string source)
        {
            if (IsFullyPatched(source)) return true;
            string patched;
            return TryPatchModernSplitBundle(source, out patched) && IsFullyPatched(patched);
        }

        private static Match RequireSingleRegexMatch(string input, string pattern, out MatchCollection allMatches)
        {
            allMatches = Regex.Matches(input, pattern);
            return allMatches.Count == 1 ? allMatches[0] : null;
        }

        private static bool TryPatchModernSplitBundle(string source, out string patched)
        {
            patched = null;
            if (!IsModernSplitSettingPage(source))
            {
                return false;
            }

            try
            {
                string current = source;
                MatchCollection matches;

                // 1. Extract getFn ("GetShoutMessage") and saveFn + codecVar ("SetShoutMessage")
                Match getMatch = RequireSingleRegexMatch(
                    current,
                    @"(?<getFn>[\w$]+)=async\(\)=>\{if\(![\w$]+\)return null;try\{const [\w$]+=\{from_src:""lol_helper_setting""\},[\w$]+=[\w$]+\(""GetShoutMessage""\)",
                    out matches);
                if (getMatch == null) return false;
                string getFn = getMatch.Groups["getFn"].Value;

                Match setMatch = RequireSingleRegexMatch(
                    current,
                    @"(?<saveFn>[\w$]+)=[\w$]+=>\{const [\w$]+=JSON\.stringify\([\w$]+\),[\w$]+=\{shout_message:(?<codec>[\w$]+)\.encode\([\w$]+\),from_src:""lol_helper_setting""\},[\w$]+=[\w$]+\(""SetShoutMessage""\)",
                    out matches);
                if (setMatch == null) return false;
                string saveFn = setMatch.Groups["saveFn"].Value;
                string codecVar = setMatch.Groups["codec"].Value;

                // 2. Patch @tencent/wegame-web-sdk import + WgAuth helper
                Match sdkMatch = RequireSingleRegexMatch(
                    current,
                    @"import\{(?<body>[^\}]+)\}from""@tencent/wegame-web-sdk"";(?:const WgAuth=\(\)=>new Promise\([\s\S]*?fail(?:\(\)\{a\(null\)\}|:\(\)=>a\(null\))\}\)\)?;)?",
                    out matches);
                if (sdkMatch == null) return false;
                string importBody = sdkMatch.Groups["body"].Value;
                Match tgpMatch = Regex.Match(importBody, @"\btgp\s+as\s+(?<tgp>[\w$]+)\b");
                if (!tgpMatch.Success) return false;
                string tgpVar = tgpMatch.Groups["tgp"].Value;
                string patchedImportBody = importBody.Contains("cookie as WgCk")
                    ? importBody
                    : Regex.Replace(importBody, @"\btgp\s+as\s+" + Regex.Escape(tgpVar) + @"\b", "tgp as " + tgpVar + ",cookie as WgCk");
                string expectedSdkBlock = "import{" + patchedImportBody + "}from\"@tencent/wegame-web-sdk\";" + BuildDynamicWgAuth(tgpVar);
                current = current.Substring(0, sdkMatch.Index) + expectedSdkBlock + current.Substring(sdkMatch.Index + sdkMatch.Length);

                // 3. Patch store read initializer: <helper>(()=>getFn(),null,{}) -> <helper>(async()=>{await WgAuth();return getFn()},null,{})
                Match readInitMatch = RequireSingleRegexMatch(
                    current,
                    @"(?<helper>[\w$]+)\((?:\(\)=>" + Regex.Escape(getFn) + @"\(\)|async\(\)=>\{await WgAuth\(\);return " + Regex.Escape(getFn) + @"\(\)\}),null,\{\}\)",
                    out matches);
                if (readInitMatch == null) return false;
                string stateHelper = readInitMatch.Groups["helper"].Value;
                string expectedReadInit = stateHelper + "(async()=>{await WgAuth();return " + getFn + "()},null,{})";
                current = current.Substring(0, readInitMatch.Index) + expectedReadInit + current.Substring(readInitMatch.Index + readInitMatch.Length);

                // 4. Locate __name:"others" component scope to patch custom shout flag, input mode, auto-reset guard & manual save handler safely
                int othersAnchor = current.IndexOf("__name:\"others\"", StringComparison.Ordinal);
                if (othersAnchor < 0 || current.IndexOf("__name:\"others\"", othersAnchor + 15, StringComparison.Ordinal) >= 0) return false;
                int othersStart = Math.Max(0, othersAnchor - 80);
                int othersEndMarker = current.IndexOf("\"__isScriptSetup\"", othersAnchor, StringComparison.Ordinal);
                if (othersEndMarker < 0) return false;
                int othersEnd = Math.Min(current.Length, othersEndMarker + 80);
                string othersChunk = current.Substring(othersStart, othersEnd - othersStart);

                Match flagMatch = RequireSingleRegexMatch(
                    othersChunk,
                    @",(?<flag>[\w$]+)=![01],(?<titleVar>[\w$]+)=""自定义"",(?<head>[\w$]+=[\w$]+\(\{__name:""others"")",
                    out matches);
                if (flagMatch == null) return false;
                string customFlag = flagMatch.Groups["flag"].Value;
                string customTitle = flagMatch.Groups["titleVar"].Value;
                string expectedFlagBlock = "," + customFlag + "=!0," + customTitle + "=\"自定义\"," + flagMatch.Groups["head"].Value;
                othersChunk = othersChunk.Substring(0, flagMatch.Index) + expectedFlagBlock + othersChunk.Substring(flagMatch.Index + flagMatch.Length);

                Match editArrMatch = RequireSingleRegexMatch(
                    othersChunk,
                    @"(?<editArr>[\w$]+)\.value=new Array\([\w$]+\)\.fill\(!0\)",
                    out matches);
                if (editArrMatch == null) return false;
                string editArr = editArrMatch.Groups["editArr"].Value;

                Match modeFnMatch = RequireSingleRegexMatch(
                    othersChunk,
                    @",(?<modeFn>[\w$]+)=(?<arg>[\w$]+)=>(?:!0|!" + Regex.Escape(customFlag) + @"|" + Regex.Escape(editArr) + @"\.value\[\k<arg>\])",
                    out matches);
                if (modeFnMatch == null) return false;
                string modeFn = modeFnMatch.Groups["modeFn"].Value;
                string modeArg = modeFnMatch.Groups["arg"].Value;
                string expectedModeFn = "," + modeFn + "=" + modeArg + "=>" + editArr + ".value[" + modeArg + "]";
                othersChunk = othersChunk.Substring(0, modeFnMatch.Index) + expectedModeFn + othersChunk.Substring(modeFnMatch.Index + modeFnMatch.Length);

                Match resetGuardMatch = RequireSingleRegexMatch(
                    othersChunk,
                    @"if\((?:!1&&)?(?<tVar>[\w$]+)===" + Regex.Escape(customTitle) + @"\)\{",
                    out matches);
                if (resetGuardMatch == null) return false;
                string expectedResetGuard = "if(!1&&" + resetGuardMatch.Groups["tVar"].Value + "===" + customTitle + "){";
                othersChunk = othersChunk.Substring(0, resetGuardMatch.Index) + expectedResetGuard + othersChunk.Substring(resetGuardMatch.Index + resetGuardMatch.Length);

                // Force-takeover WeGame reactive announceList view so all 10 custom phrases render live inside <WgSelect>
                Match initListMatch = RequireSingleRegexMatch(
                    othersChunk,
                    @"(?<initFn>[\w$]+)=\(\)=>\{const (?<arr>[\w$]+)=\[\.\.\.(?<orig>[\w$]+)\.value(?:,\{title:" + Regex.Escape(customTitle) + @",list:(?<cur2>[\w$]+)\.value\.contents\})?\];(?<aList>[\w$]+)\.value=\k<arr>,(?<pIdx>[\w$]+)\.value=(?:\k<aList>\.value\.findIndex\([\w$]+=>[\w$]+\.title===(?<cur1>[\w$]+)\.value\.title\)|\k<arr>\.length-1)\}",
                    out matches);
                if (initListMatch != null)
                {
                    string initFn = initListMatch.Groups["initFn"].Value;
                    string arrVar = initListMatch.Groups["arr"].Value;
                    string origVar = initListMatch.Groups["orig"].Value;
                    string aListVar = initListMatch.Groups["aList"].Value;
                    string pIdxVar = initListMatch.Groups["pIdx"].Value;
                    string curSetVar = initListMatch.Groups["cur1"].Success
                        ? initListMatch.Groups["cur1"].Value
                        : initListMatch.Groups["cur2"].Value;
                    string expectedInitList = initFn + "=()=>{const " + arrVar + "=[..." + origVar + ".value,{title:" + customTitle + ",list:" + curSetVar + ".value.contents}];" + aListVar + ".value=" + arrVar + "," + pIdxVar + ".value=" + arrVar + ".length-1}";
                    othersChunk = othersChunk.Substring(0, initListMatch.Index) + expectedInitList + othersChunk.Substring(initListMatch.Index + initListMatch.Length);
                }

                Match toastMatch = RequireSingleRegexMatch(
                    othersChunk,
                    @"(?<toast>[\w$]+)\.info\(\{description:""确认恢复默认喊话吗？""",
                    out matches);
                if (toastMatch == null) return false;
                string toastVar = toastMatch.Groups["toast"].Value;

                Match saveHandlerMatch = RequireSingleRegexMatch(
                    othersChunk,
                    @"(?<sh>[\w$]+)=(?:async)?\(\)=>\{(?:globalThis\._wH=0;)?const (?<acc>[\w$]+)=\{\},(?<pl>[\w$]+)=\{title:(?<cur>[\w$]+)\.value\.title,key:\k<cur>\.value\.key,\.\.\.\k<cur>\.value\.contents\.reduce\(\((?<r1>[\w$]+),(?<r2>[\w$]+),(?<r3>[\w$]+)\)=>\(\{\.\.\.\k<r1>,\[\k<r3>\]:\k<r2>\}\),\k<acc>\)\};(?:" + Regex.Escape(saveFn) + @"\(\k<pl>\)|(?:let m=""ERR"";)?try\{await WgAuth\(\);const V=await " + Regex.Escape(saveFn) + @"\(\k<pl>\)[\s\S]*?" + Regex.Escape(toastVar) + @"\.info\(\{description:(?:m|""保存失败"")\}\)\}?)\}",
                    out matches);
                if (saveHandlerMatch == null) return false;
                string sh = saveHandlerMatch.Groups["sh"].Value;
                string acc = saveHandlerMatch.Groups["acc"].Value;
                string pl = saveHandlerMatch.Groups["pl"].Value;
                string cur = saveHandlerMatch.Groups["cur"].Value;
                string r1 = saveHandlerMatch.Groups["r1"].Value;
                string r2 = saveHandlerMatch.Groups["r2"].Value;
                string r3 = saveHandlerMatch.Groups["r3"].Value;
                string expectedSaveHandler = sh + "=async()=>{globalThis._wH=0;const " + acc + "={}," + pl + "={title:" + cur + ".value.title,key:" + cur + ".value.key,..." + cur + ".value.contents.reduce((" + r1 + "," + r2 + "," + r3 + ")=>({..." + r1 + ",[" + r3 + "]:" + r2 + "})," + acc + ")};let m=\"ERR\";try{await WgAuth();const V=await " + saveFn + "(" + pl + ");if(V?.result?.error_code===0)m=\"OK\"}catch{}" + toastVar + ".info({description:m})}";
                othersChunk = othersChunk.Substring(0, saveHandlerMatch.Index) + expectedSaveHandler + othersChunk.Substring(saveHandlerMatch.Index + saveHandlerMatch.Length);

                current = current.Substring(0, othersStart) + othersChunk + current.Substring(othersEnd);

                // 5. Locate __name:"index" root component scope to patch strong-override mount polling & unmount cleanup
                int indexAnchor = current.IndexOf("__name:\"index\"", StringComparison.Ordinal);
                if (indexAnchor < 0 || current.IndexOf("__name:\"index\"", indexAnchor + 14, StringComparison.Ordinal) >= 0) return false;
                string indexChunk = current.Substring(indexAnchor);

                Match stateVarsMatch = RequireSingleRegexMatch(
                    indexChunk,
                    @"\{settingData:(?<sData>[\w$]+),executeSettings:[\w$]+,pureMode:(?<pMode>[\w$]+),setPureMode:[\w$]+\}=[\w$]+\(\),\{originalAnnounceList:[\w$]+,executeCurAnnounce:(?<execCur>[\w$]+)\}=[\w$]+\(\)",
                    out matches);
                if (stateVarsMatch == null) return false;
                string sData = stateVarsMatch.Groups["sData"].Value;
                string pMode = stateVarsMatch.Groups["pMode"].Value;
                string execCur = stateVarsMatch.Groups["execCur"].Value;

                Match mountBlockMatch = RequireSingleRegexMatch(
                    indexChunk,
                    @";(?<onMount>[\w$]+)\(\(\)=>\{(?:const (?:g=globalThis,)?s=async\(\)=>\{[\s\S]*?\)," + @")?(?<tail>[\w$]+\(""setting""\),[\w$]+\(""mounted""\),window\.addEventListener\(""popstate"",(?<popFn>[\w$]+)\),window\.addEventListener\(""hashchange"",\k<popFn>\),[\w$]+\(\),[\w$]+\(\)\}\))",
                    out matches);
                if (mountBlockMatch == null) return false;
                string onMount = mountBlockMatch.Groups["onMount"].Value;
                string mountTail = mountBlockMatch.Groups["tail"].Value;
                string expectedMountBlock = ";" + BuildDynamicSplitStrongMount(onMount, mountTail, getFn, saveFn, codecVar, pMode, sData, execCur);
                indexChunk = indexChunk.Substring(0, mountBlockMatch.Index) + expectedMountBlock + indexChunk.Substring(mountBlockMatch.Index + mountBlockMatch.Length);

                Match unmountMatch = RequireSingleRegexMatch(
                    indexChunk,
                    @",(?<onUnmount>[\w$]+)\(\(\)=>\{(?:globalThis\.__wgst&&clearInterval\(globalThis\.__wgst\),)?window\.removeEventListener\(""popstate"",",
                    out matches);
                if (unmountMatch == null) return false;
                string onUnmount = unmountMatch.Groups["onUnmount"].Value;
                string expectedUnmount = "," + onUnmount + "(()=>{globalThis.__wgst&&clearInterval(globalThis.__wgst),window.removeEventListener(\"popstate\",";
                indexChunk = indexChunk.Substring(0, unmountMatch.Index) + expectedUnmount + indexChunk.Substring(unmountMatch.Index + unmountMatch.Length);

                patched = current.Substring(0, indexAnchor) + indexChunk;
                return true;
            }
            catch
            {
                patched = null;
                return false;
            }
        }

        private static bool IsModernSplitBundlePatched(string source)
        {
            if (!IsModernSplitSettingPage(source)) return false;
            if (!source.Contains("cookie as WgCk")
                || !source.Contains("const WgAuth=()=>new Promise(")
                || !source.Contains(Endpoint)
                || !source.Contains("M.resultUrl+n+\"&stage=\"+t")
                || !source.Contains("R(-2)")
                || !source.Contains("globalThis.__wgst&&clearInterval(globalThis.__wgst),window.removeEventListener(\"popstate\","))
            {
                return false;
            }
            string rePatched;
            return TryPatchModernSplitBundle(source, out rePatched) && string.Equals(rePatched, source, StringComparison.Ordinal);
        }

        private static bool IsFullyPatched(string source)
        {
            bool legacyPatched = source.Contains("Ln=!0")
                && source.Contains("e=p=>A.value[p]")
                && source.Contains("m as Gt")
                && source.Contains(NewImport)
                && source.Contains(NewRead)
                && (source.Contains(NewSave) || source.Contains(CurrentNewSave))
                && source.Contains(Endpoint)
                && source.Contains("m.resultUrl+n+\"&stage=\"+t")
                && (source.Contains(StrongMount) || source.Contains(CurrentStrongMount))
                && (!source.Contains("if(p===he){") || source.Contains("if(!1&&p===he){"))
                && source.Contains("r(-2)");
            bool v675Patched = source.Contains("Ls=!0")
                && source.Contains("l=b=>f.value[b]")
                && source.Contains("On.decode(")
                && source.Contains(V675NewImport)
                && source.Contains(V675NewRead)
                && source.Contains(V675NewSave)
                && source.Contains(Endpoint)
                && source.Contains("M.resultUrl+n+\"&stage=\"+t")
                && source.Contains(V675StrongMount)
                && (!source.Contains("if(b===Be){") || source.Contains("if(!1&&b===Be){"))
                && (!source.Contains("ee=()=>{const b=[...a.value];x.value=b,F.value=x.value.findIndex(L=>L.title===d.value.title)}")
                    || source.Contains("ee=()=>{const b=[...a.value,{title:Be,list:d.value.contents}];x.value=b,F.value=b.length-1}"))
                && (!source.Contains(V675OldUnmount) || source.Contains(V675NewUnmount))
                && source.Contains("R(-2)");
            return legacyPatched || v675Patched || IsModernSplitBundlePatched(source);
        }

        private static string ReplaceExactlyOnce(string source, string oldValue, string newValue, string label)
        {
            int first = source.IndexOf(oldValue, StringComparison.Ordinal);
            if (first < 0 || source.IndexOf(oldValue, first + oldValue.Length, StringComparison.Ordinal) >= 0)
            {
                throw new InvalidOperationException(label + "的版本特征不是唯一匹配，已停止修改。");
            }
            return source.Substring(0, first) + newValue + source.Substring(first + oldValue.Length);
        }

        private static bool HasGzipHeader(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            {
                return stream.ReadByte() == 0x1f && stream.ReadByte() == 0x8b;
            }
        }

        private static string ReadGzipText(string path)
        {
            using (FileStream file = File.OpenRead(path))
            using (GZipStream gzip = new GZipStream(file, CompressionMode.Decompress))
            using (StreamReader reader = new StreamReader(gzip, Encoding.UTF8, true))
            {
                return reader.ReadToEnd();
            }
        }

        private static void VerifyGzip(string path, bool requirePatched)
        {
            string source = ReadGzipText(path);
            if (source.Length == 0 || (requirePatched && !IsFullyPatched(source)))
            {
                throw new InvalidDataException("候选缓存解压或补丁完整性验证失败。");
            }
        }

        private static string BuildEntropy(int length, string salt)
        {
            StringBuilder builder = new StringBuilder(length + 64);
            int index = 0;
            using (SHA256 algorithm = SHA256.Create())
            {
                while (builder.Length < length)
                {
                    byte[] hash = algorithm.ComputeHash(Encoding.UTF8.GetBytes(salt + "-" + index.ToString(CultureInfo.InvariantCulture)));
                    for (int i = 0; i < hash.Length; i++)
                    {
                        builder.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                    }
                    index++;
                }
            }
            return builder.ToString(0, length);
        }

        private static string JsonEscape(string value)
        {
            StringBuilder result = new StringBuilder();
            foreach (char c in value)
            {
                switch (c)
                {
                    case '\\': result.Append("\\\\"); break;
                    case '"': result.Append("\\\""); break;
                    case '\b': result.Append("\\b"); break;
                    case '\f': result.Append("\\f"); break;
                    case '\n': result.Append("\\n"); break;
                    case '\r': result.Append("\\r"); break;
                    case '\t': result.Append("\\t"); break;
                    default:
                        if (c < 32)
                        {
                            result.Append("\\u");
                            result.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            result.Append(c);
                        }
                        break;
                }
            }
            return result.ToString();
        }

        private static bool HasAllPrefix(string value)
        {
            if (!value.StartsWith("/all", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return value.Length == 4 || char.IsWhiteSpace(value[4]);
        }

        private static void ReportProgress(Action<int, string> progress, int value, string text)
        {
            if (progress != null)
            {
                progress(Math.Max(0, Math.Min(100, value)), text);
            }
        }

        private sealed class CacheCandidate
        {
            public string Path;
            public string CacheDirectory;
            public bool IsSplitV675;
            public string Source;
            public DateTime FileWriteTime;
        }

        private sealed class CompressionCandidate
        {
            public string Path;
            public long Length;
            public int PadLength;
        }
    }
}
