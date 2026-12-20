using System;
using System.Collections.Generic;
using System.Text;
using System.Linq;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

// Per-query FTS5 snapshot. No index file, stale documents or query strings on disk.
sealed class FullText:IDisposable {
 const string dll="winsqlite3.dll";
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open(string name,out IntPtr db);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_exec(IntPtr db,string sql,IntPtr cb,IntPtr arg,IntPtr err);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_prepare_v2(IntPtr db,string sql,int n,out IntPtr stmt,IntPtr tail);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_bind_text(IntPtr stmt,int pos,byte[] data,int len,IntPtr destroy);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(IntPtr stmt);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_reset(IntPtr stmt);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_column_int(IntPtr stmt,int idx);
 [DllImport(dll,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(IntPtr stmt);
 IntPtr db,insert;
 static void Check(int rc){if(rc!=0)throw new Problem("Index de recherche Windows indisponible.");}
 IntPtr Prepare(string sql){IntPtr stmt;Check(sqlite3_prepare_v2(db,sql,-1,out stmt,IntPtr.Zero));return stmt;}
 static void Bind(IntPtr stmt,string s){var b=Encoding.UTF8.GetBytes(s);Check(sqlite3_bind_text(stmt,1,b,b.Length,new IntPtr(-1)));}
 public FullText(){
  try{
   Check(sqlite3_open(":memory:",out db));
   Check(sqlite3_exec(db,"PRAGMA temp_store=MEMORY;CREATE VIRTUAL TABLE docs USING fts5(body,tokenize='unicode61 remove_diacritics 2');BEGIN",IntPtr.Zero,IntPtr.Zero,IntPtr.Zero));
   insert=Prepare("INSERT INTO docs(body) VALUES(?)");
  }catch{Dispose();throw;}
 }
 public void Add(string s){Bind(insert,s);if(sqlite3_step(insert)!=101)Check(-1);Check(sqlite3_reset(insert));}
 public IEnumerable<int> Match(string query,string mode){
  var words=Regex.Matches(query,@"[\p{L}\p{N}\p{M}]+").Cast<Match>().Select(m=>"\""+m.Value+"\"").ToArray();
  if(words.Length==0||words.Length>48)throw new Problem("Saisis entre 1 et 48 mots.");
  string expr=mode=="phrase"?"\""+query.Replace("\"","\"\"")+"\"":String.Join(mode=="any"?" OR ":" AND ",words);
  var stmt=Prepare("SELECT rowid FROM docs WHERE docs MATCH ? ORDER BY rank,rowid");
  try{
   Bind(stmt,expr);
   int rc;while((rc=sqlite3_step(stmt))==100)yield return sqlite3_column_int(stmt,0)-1;
   if(rc!=101)Check(rc);
  }finally{sqlite3_finalize(stmt);}
 }
 public void Dispose(){
  if(insert!=IntPtr.Zero)sqlite3_finalize(insert);
  if(db!=IntPtr.Zero)sqlite3_close(db);
  insert=db=IntPtr.Zero;
 }
}
