#include <windows.h>
#include "onnxruntime_c_api.h"
#include <iostream>
#include <fstream>
#include <vector>
#include <array>
#include <unordered_map>
#include <string>
#include <cmath>
#include <io.h>
#include <fcntl.h>
using namespace std;
struct Piece {int id;float score;};
unordered_map<wstring,Piece> pieces;
int longest=0;
wstring wide(const string &x){
 int n=MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,x.data(),(int)x.size(),nullptr,0);
 if(!n)throw 1;
 wstring w(n,L' ');
 MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,x.data(),(int)x.size(),w.data(),n);return w;
}
void load(){
 ifstream f("vocab.bin",ios::binary);
 int n=0;f.read((char*)&n,4);if(n!=250002)throw 1;
 pieces.reserve(n);
 for(int i=0;i<n;++i){
  int k;float s;f.read((char*)&k,4);f.read((char*)&s,4);
  if(!f||k<=0||k>2048)throw 1;
  string b(k,' ');f.read(b.data(),k);if(!f)throw 1;
  if(i<4)continue;
  auto w=wide(b);
  longest=max(longest,(int)w.size());
  pieces.emplace(move(w),Piece{i,s});
 }
}
// Highest-scoring unigram segmentation of a whitespace-delimited piece.
void word(const wstring &w,vector<int64_t> &ids){
 int n=(int)w.size();
 vector<float> score(n+1,-1e30f);
 vector<int> prev(n+1,-1),symbol(n+1,3);
 score[0]=0;
 for(int i=0;i<n;++i){
  if(score[i]<=-1e29f)continue;
  int width=(IS_HIGH_SURROGATE(w[i])&&i+1<n&&IS_LOW_SURROGATE(w[i+1]))?2:1;
  bool known=false;
  for(int j=i+width;j<=min(n,i+longest);++j){
   auto p=pieces.find(w.substr(i,j-i));if(p==pieces.end())continue;
   if(j==i+width)known=true;
   float v=score[i]+p->second.score;
   if(v>score[j]){score[j]=v;prev[j]=i;symbol[j]=p->second.id;}
  }
  if(!known&&score[i]-40>score[i+width]){score[i+width]=score[i]-40;prev[i+width]=i;}
 }
 vector<int> seq;
 for(int i=n;i>0;i=prev[i])seq.push_back(symbol[i]);
 for(auto it=seq.rbegin();it!=seq.rend()&&ids.size()<255;++it)
  if(*it!=3||ids.back()!=3)ids.push_back(*it);
}
vector<int64_t> tokens(string x){
 auto in=wide(x);int n=NormalizeString(NormalizationKC,in.data(),(int)in.size(),nullptr,0);
 if(n<=0)throw 1;
 wstring norm(n,L' ');
 n=NormalizeString(NormalizationKC,in.data(),(int)in.size(),norm.data(),n);
 if(n<=0)throw 1;
 vector<int64_t> ids{0};
 wstring w;
 for(int i=0;i<=n&&ids.size()<255;++i){
  if(i==n||norm[i]<=32||iswspace(norm[i])){
   if(!w.empty())word(w,ids);
   w.clear();
  }else{if(w.empty())w.push_back(0x2581);w.push_back(norm[i]);}
 }
 ids.push_back(2);return ids;
}
const OrtApi *api;
void ck(OrtStatus *err){
 if(err){cerr<<api->GetErrorMessage(err)<<endl;api->ReleaseStatus(err);throw 2;}
}
int main(){
 try{
  _setmode(_fileno(stdout),_O_BINARY);_setmode(_fileno(stdin),_O_BINARY);
  auto dll=LoadLibraryExW(L"onnxruntime.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32);
  if(!dll)return 3;
  auto get=(decltype(&OrtGetApiBase))GetProcAddress(dll,"OrtGetApiBase");
  if(!get||!(api=get()->GetApi(ORT_API_VERSION)))return 4;
  load();
  OrtEnv *env;ck(api->CreateEnv(ORT_LOGGING_LEVEL_ERROR,"SpokenMark",&env));
  ck(api->DisableTelemetryEvents(env));
  OrtSessionOptions *opts;ck(api->CreateSessionOptions(&opts));
  ck(api->SetIntraOpNumThreads(opts,2));ck(api->SetInterOpNumThreads(opts,1));
  ck(api->AddSessionConfigEntry(opts,"session.intra_op.allow_spinning","0"));
  ck(api->SetSessionGraphOptimizationLevel(opts,ORT_ENABLE_ALL));
  OrtSession *session;
  ck(api->CreateSession(env,L"model_quantized.onnx",opts,&session));
  OrtMemoryInfo *mem;ck(api->CreateCpuMemoryInfo(OrtArenaAllocator,OrtMemTypeDefault,&mem));
  const char* names[]={"input_ids","attention_mask","token_type_ids"};
  const char* outputs[]={"last_hidden_state"};
  string line;
  while(getline(cin,line)){
   if(line.empty()||line.size()>20000)break;
   auto ids=tokens(line);size_t n=ids.size();
   vector<int64_t> mask(n,1),zero(n,0);
   int64_t shape[]={1,(int64_t)n};
   int64_t *buffers[]={ids.data(),mask.data(),zero.data()};
   OrtValue *values[3],*out=nullptr;
   for(int i=0;i<3;i++)ck(api->CreateTensorWithDataAsOrtValue(mem,buffers[i],n*8,shape,2,ONNX_TENSOR_ELEMENT_DATA_TYPE_INT64,&values[i]));
   ck(api->Run(session,nullptr,names,values,3,outputs,1,&out));
   OrtTensorTypeAndShapeInfo *type;ck(api->GetTensorTypeAndShape(out,&type));
   size_t count;ck(api->GetTensorShapeElementCount(type,&count));
   ONNXTensorElementDataType dtype;ck(api->GetTensorElementType(type,&dtype));
   if(dtype!=ONNX_TENSOR_ELEMENT_DATA_TYPE_FLOAT||count!=384*n)return 5;
   float *data;ck(api->GetTensorMutableData(out,(void**)&data));
   array<float,384> vector{};
   for(size_t i=0;i<count;++i)vector[i%384]+=data[i];
   double sum=0;for(float v:vector)sum+=v*v;
   if(!(sum>0)||!isfinite(sum))return 6;
   for(auto &v:vector)v=(float)(v/sqrt(sum));
   cout.write((const char*)vector.data(),vector.size()*sizeof(float));cout.flush();
   if(!cout)break;
   api->ReleaseTensorTypeAndShapeInfo(type);api->ReleaseValue(out);
   for(auto *t:values)api->ReleaseValue(t);
  }
  api->ReleaseMemoryInfo(mem);api->ReleaseSession(session);api->ReleaseSessionOptions(opts);api->ReleaseEnv(env);
  return 0;
 }catch(...){return 1;}
}
