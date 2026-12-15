// Opt-in DX11 verification only. Queues timestamps on Unity's render thread.
// Each batch is retired after its last timed frame, never inside a timed frame.
#include <d3d11.h>
#include <atomic>
#include <wrl/client.h>
using Microsoft::WRL::ComPtr;
static constexpr int N=240, K=7;
static ComPtr<ID3D11DeviceContext> ctx;
static ComPtr<ID3D11Query> period, q[N][K];
static unsigned long long stamps[N][K];
static double result[N][6];
static std::atomic<int> status{0};
static int row=0;
static bool brush=false;
static bool read(ID3D11Query* query,void* dest,UINT size){
    auto until=GetTickCount64()+10000;
    HRESULT hr;
    while((hr=ctx->GetData(query,dest,size,0))==S_FALSE){
        if(GetTickCount64()>until)return false;
        Sleep(1);
    }
    return hr==S_OK;
}
static void __stdcall stamp(int id){
    if(id==8 || id==9){
        brush=id==9;row=0;ctx->Begin(period.Get());return;
    }
    if(id>=0 && id<K){
        if(row>=N){status=-2;return;}
        ctx->End(q[row][id].Get());
        if(id==6)row++;
        return;
    }
    if(id!=10)return;
    ctx->End(period.Get());ctx->Flush();
    D3D11_QUERY_DATA_TIMESTAMP_DISJOINT freq{};
    if(row!=N||!read(period.Get(),&freq,sizeof(freq))||freq.Disjoint||!freq.Frequency){status=-1;return;}
    for(int i=0;i<N;i++){
        for(int j=0;j<K;j++){
            if(!brush && j>0 && j<6)continue;
            if(!read(q[i][j].Get(),&stamps[i][j],8)){status=-3;return;}
        }
        auto elapsed=[&](int a,int b){return stamps[i][b]>=stamps[i][a]?(stamps[i][b]-stamps[i][a])*1000./freq.Frequency:-1.;};
        result[i][0]=elapsed(0,6);
        result[i][1]=brush?elapsed(1,5):-1;
        for(int j=1;j<5;j++)result[i][j+1]=brush?elapsed(j,j+1):-1;
    }
    status=1;
}
#define API extern "C" __declspec(dllexport)
API void* setupClock(ID3D11Resource* resource){
    ComPtr<ID3D11Device> dev;
    resource->GetDevice(&dev);dev->GetImmediateContext(&ctx);
    D3D11_QUERY_DESC type{D3D11_QUERY_TIMESTAMP_DISJOINT,0};
    if(FAILED(dev->CreateQuery(&type,&period)))return nullptr;
    type.Query=D3D11_QUERY_TIMESTAMP;
    for(auto& frame:q)for(auto& query:frame)
        if(FAILED(dev->CreateQuery(&type,&query)))return nullptr;
    return reinterpret_cast<void*>(stamp);
}
API void resetClock(){status=0;}
API int clockStatus(){return status.load();}
API double readClock(int i,int j){return i>=0&&i<N&&j>=0&&j<6?result[i][j]:-1;}
API void releaseClock(){
    for(auto& frame:q)for(auto& query:frame)query.Reset();
    period.Reset();ctx.Reset();
}
