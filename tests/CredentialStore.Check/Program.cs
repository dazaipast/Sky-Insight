using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using SkyInsight;
var path=Path.Combine(Path.GetTempPath(),"sky-vault-check-"+Guid.NewGuid()+".dat");
try {
 var store=new CredentialStore(path);
 if(store.Read().Count!=0)throw new Exception("Missing store should be empty");
 const string key="synthetic-test-key-never-sent";
 store.Write(new Dictionary<string,Credential>{{"studio",new(key,"test-folder")}});
 if(Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains(key))throw new Exception("Plaintext key on disk");
 var reread=new CredentialStore(path);
 if(reread.Read()["studio"].Key!=key)throw new Exception("Round trip failed");
 reread.Write(new());
 if(reread.Read().Count!=0)throw new Exception("Delete failed");
 Console.WriteLine("DPAPI encrypted persistence, reload and delete: OK");
} finally { if(File.Exists(path))File.Delete(path); }
