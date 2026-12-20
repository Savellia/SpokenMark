import struct,os
import numpy as np
from pathlib import Path
src=Path("outputs/Whisper/ggml-large-v3-turbo.bin")
f=src.open("rb")
def ints(k):return struct.unpack("<"+"i"*k,f.read(k*4))
h=ints(12)
print(h)
m,a=ints(2);f.seek(m*a*4,1)
for _ in range(ints(1)[0]):f.seek(ints(1)[0],1)
weights={}
while f.tell()<src.stat().st_size:
 n,k,dt=ints(3)
 shape=ints(n)[::-1]
 name=f.read(k).decode()
 typ=[np.float32,np.float16][dt]
 weights[name]=(shape,typ,f.tell())
 f.seek(int(np.prod(shape))*np.dtype(typ).itemsize,1)
print(len(weights),list((key,v[0]) for key,v in weights.items() if key.startswith("encoder.") and (".blocks." not in key or ".blocks.0." in key)))
import openvino as ov
import openvino.opset13 as op
def tensor(name):
 shape,typ,offset=weights[name]
 arr=np.memmap(src,mode="c",shape=shape,dtype=typ,offset=offset)
 val=op.constant(arr,shared_memory=True)
 if typ==np.float16:return op.convert(val,"f32")
 return val
def linear(x,n):
 a=op.matmul(x,tensor(n+".weight"),False,True)
 return op.add(a,tensor(n+".bias")) if n+".bias" in weights else a
def norm(x,n):
 y=op.mvn(x,np.array([-1],dtype=np.int64),True,1e-5,"inside_sqrt")
 return op.add(op.multiply(y,tensor(n+".weight")),tensor(n+".bias"))
def att(x,n):
 def proj(tag):
  return op.transpose(op.reshape(linear(x,n+"."+tag),[1,1500,20,64],False),[0,2,1,3])
 z=op.scaled_dot_product_attention(proj("query"),proj("key"),proj("value"),causal=False)
 return linear(op.reshape(op.transpose(z,[0,2,1,3]),[1,1500,1280],False),n+".out")
inp=op.parameter([1,128,3000],np.float32,name="mel")
x=inp
for j in (1,2):
 n="encoder.conv"+str(j)
 x=op.gelu(op.add(op.convolution(x,tensor(n+".weight"),[j],[1],[1],[1]),tensor(n+".bias")),"erf")
x=op.add(op.transpose(x,[0,2,1]),tensor("encoder.positional_embedding"))
for j in range(32):
 n="encoder.blocks."+str(j)+"."
 x=op.add(x,att(norm(x,n+"attn_ln"),n+"attn"))
 x=op.add(x,linear(op.gelu(linear(norm(x,n+"mlp_ln"),n+"mlp.0"),"erf"),n+"mlp.2"))
x=norm(x,"encoder.ln_post")
model=ov.Model([x],[inp],"SpokenMark")
print(model,flush=True)
ov.serialize(model,str(src.with_name(src.stem+"-encoder-openvino.xml")))
