using System;
using System.IO;
using System.Runtime.InteropServices;
using NAudio.Wave;

// The application writes 16-bit mono at 16 kHz. libFLAC seeks to a sample,
// including inside a frame. Windows' compressed stream seek can return an
// earlier key point. Keep the same seekable input for plain and protected files.
internal sealed class FlacWaveStream : WaveStream {
 const CallingConvention Cdecl=CallingConvention.Cdecl;
 [UnmanagedFunctionPointer(Cdecl)] delegate int ReadFn(IntPtr d,IntPtr data,ref UIntPtr size,IntPtr context);
 [UnmanagedFunctionPointer(Cdecl)] delegate int SeekFn(IntPtr d,ulong offset,IntPtr context);
 [UnmanagedFunctionPointer(Cdecl)] delegate int GetFn(IntPtr d,out ulong value,IntPtr context);
 [UnmanagedFunctionPointer(Cdecl)] delegate int EofFn(IntPtr d,IntPtr context);
 [UnmanagedFunctionPointer(Cdecl)] delegate int WriteFn(IntPtr d,IntPtr frame,IntPtr buffers,IntPtr context);
 [UnmanagedFunctionPointer(Cdecl)] delegate void ErrorFn(IntPtr d,int status,IntPtr context);

 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern IntPtr LoadLibraryEx(string name,IntPtr reserved,uint flags);
 [DllImport("kernel32.dll",ExactSpelling=true,CharSet=CharSet.Ansi)]
 static extern IntPtr GetProcAddress(IntPtr lib,string name);
 [UnmanagedFunctionPointer(Cdecl)] delegate IntPtr CreateFn();
 [UnmanagedFunctionPointer(Cdecl)] delegate void DeleteFn(IntPtr decoder);
 [UnmanagedFunctionPointer(Cdecl)] delegate int InitFn(IntPtr decoder,ReadFn read,SeekFn seek,GetFn tell,GetFn length,EofFn eof,WriteFn write,IntPtr metadata,ErrorFn error,IntPtr context);
 [UnmanagedFunctionPointer(Cdecl)] delegate int StepFn(IntPtr decoder);
 [UnmanagedFunctionPointer(Cdecl)] delegate ulong SamplesFn(IntPtr decoder);
 [UnmanagedFunctionPointer(Cdecl)] delegate int JumpFn(IntPtr decoder,ulong sample);
 static class Native {
  // Load only the copy beside this installation, on first playback.
  static readonly IntPtr Library=LoadLibraryEx(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Whisper","Flac","libFLAC.dll"),IntPtr.Zero,0x100|0x800);
  static T Bind<T>(string name) where T:Delegate {
   if(Library==IntPtr.Zero)throw new DllNotFoundException("libFLAC.dll");
   var entry=GetProcAddress(Library,"FLAC__stream_decoder_"+name);
   if(entry==IntPtr.Zero)throw new EntryPointNotFoundException(name);
   return Marshal.GetDelegateForFunctionPointer<T>(entry);
  }
  internal static readonly CreateFn Create=Bind<CreateFn>("new");
  internal static readonly DeleteFn Delete=Bind<DeleteFn>("delete");
  internal static readonly InitFn Init=Bind<InitFn>("init_stream");
  internal static readonly StepFn Metadata=Bind<StepFn>("process_until_end_of_metadata");
  internal static readonly SamplesFn Samples=Bind<SamplesFn>("get_total_samples");
  internal static readonly StepFn Next=Bind<StepFn>("process_single");
  internal static readonly JumpFn Jump=Bind<JumpFn>("seek_absolute");
 }
 readonly Stream input;
 readonly WaveFormat format=new WaveFormat(16000,16,1);
 readonly byte[] encoded=new byte[65536],pcm=new byte[65535*2];
 readonly int[] decoded=new int[65535];
 readonly long length;
 // Hold the delegates alive until the native decoder has been deleted.
 readonly ReadFn read; readonly SeekFn seek; readonly GetFn tell,size;
 readonly EofFn eof; readonly WriteFn write; readonly ErrorFn error;
 IntPtr decoder;
 int cursor,available;
 long position;
 bool failed;

 public FlacWaveStream(Stream input){
  this.input=input;
  read=ReadEncoded;seek=SeekInput;tell=Tell;size=SizeOfInput;eof=Eof;
  write=OnFrame;error=delegate{failed=true;};
  decoder=Native.Create();
  if(decoder==IntPtr.Zero)throw new OutOfMemoryException();
  try{
   Require(Native.Init(decoder,read,seek,tell,size,eof,write,IntPtr.Zero,error,IntPtr.Zero)==0);
   Require(Native.Metadata(decoder)!=0);
   length=checked((long)Native.Samples(decoder)*2);
   Require(length>0);
  }catch{Dispose();throw;}
 }
 void Require(bool ok){
  if(!ok||failed)throw new InvalidDataException("Lecture FLAC impossible ou format de piste inattendu.");
 }
 int ReadEncoded(IntPtr d,IntPtr dest,ref UIntPtr bytes,IntPtr ctx){
  try{
   int count=(int)Math.Min(bytes.ToUInt64(),(ulong)encoded.Length);
   if(count==0)return 2;
   int n=input.Read(encoded,0,count);
   bytes=(UIntPtr)(uint)n;
   if(n==0)return 1;
   Marshal.Copy(encoded,0,dest,n);return 0;
  }catch{bytes=UIntPtr.Zero;failed=true;return 2;}
 }
 int SeekInput(IntPtr d,ulong offset,IntPtr ctx){
  try{input.Position=checked((long)offset);return 0;}catch{failed=true;return 1;}
 }
 int Tell(IntPtr d,out ulong value,IntPtr ctx){
  try{value=(ulong)input.Position;return 0;}catch{value=0;failed=true;return 1;}
 }
 int SizeOfInput(IntPtr d,out ulong value,IntPtr ctx){
  try{value=(ulong)input.Length;return 0;}catch{value=0;failed=true;return 1;}
 }
 int Eof(IntPtr d,IntPtr ctx){
  try{return input.Position>=input.Length?1:0;}catch{failed=true;return 1;}
 }
 int OnFrame(IntPtr d,IntPtr frame,IntPtr channels,IntPtr ctx){
  try{
   // FLAC__FrameHeader starts with blocksize, rate, channels, assignment, bits.
   // The callback on a seek contains only the requested tail of the frame.
   int n=Marshal.ReadInt32(frame);
   if(n<1||n>decoded.Length||Marshal.ReadInt32(frame,4)!=16000||
      Marshal.ReadInt32(frame,8)!=1||Marshal.ReadInt32(frame,16)!=16){failed=true;return 1;}
   Marshal.Copy(Marshal.ReadIntPtr(channels),decoded,0,n);
   for(int i=0;i<n;i++){pcm[2*i]=(byte)decoded[i];pcm[2*i+1]=(byte)(decoded[i]>>8);}
   cursor=0;available=2*n;return 0;
  }catch{failed=true;return 1;}
 }
 public override WaveFormat WaveFormat{get{return format;}}
 public override long Length{get{return length;}}
 public override long Position{
  get{return position;}
  set{
   if(decoder==IntPtr.Zero)throw new ObjectDisposedException("FLAC");
   if(value<0||value>length)throw new ArgumentOutOfRangeException("value");
   value-=value%2;
   if(value==position)return;
   cursor=available=0;
   if(value!=length)Require(Native.Jump(decoder,(ulong)(value/2))!=0);
   position=value;
  }
 }
 public override int Read(byte[] buffer,int offset,int count){
  if(decoder==IntPtr.Zero)throw new ObjectDisposedException("FLAC");
  if(buffer==null)throw new ArgumentNullException("buffer");
  if(offset<0||count<0||offset>buffer.Length-count)throw new ArgumentOutOfRangeException();
  int wanted=(int)Math.Min(count,length-position),copied=0;
  while(copied<wanted){
   if(cursor==available)Require(Native.Next(decoder)!=0&&available>cursor);
   int n=Math.Min(available-cursor,wanted-copied);
   Buffer.BlockCopy(pcm,cursor,buffer,offset+copied,n);
   copied+=n;cursor+=n;position+=n;
  }
  return copied;
 }
 protected override void Dispose(bool disposing){
  if(decoder!=IntPtr.Zero){Native.Delete(decoder);decoder=IntPtr.Zero;}
  base.Dispose(disposing);
 }
}
