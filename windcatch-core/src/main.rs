use std::{env, ffi::OsString, path::PathBuf, process::{Command, ExitCode}};

struct Args { url: String, output: Option<PathBuf>, curl: OsString, ffmpeg: OsString, yt_dlp: OsString }
fn usage() {
    println!("windcatch-core — direct media and HLS downloader\n\nUSAGE:\n  windcatch-core <URL> [-o|--output <FILE>] [--curl <PATH>] [--ffmpeg <PATH>] [--yt-dlp <PATH>]\n\nDirect media URLs use curl, HLS .m3u8 uses FFmpeg, and webpage URLs use yt-dlp.\nInstall these tools and make them available on PATH, or pass executable paths.\n\nExamples:\n  windcatch-core https://example.org/video.mp4\n  windcatch-core https://example.org/master.m3u8 -o episode.mp4");
}
fn parse_args() -> Result<Option<Args>, String> {
    let mut it=env::args_os().skip(1); let mut url=None; let mut output=None;
    let mut curl=OsString::from("curl"); let mut ffmpeg=OsString::from("ffmpeg"); let mut yt_dlp=OsString::from("yt-dlp");
    while let Some(a)=it.next() {
        if a=="--help" || a=="-h" { return Ok(None); }
        if a=="-o" || a=="--output" { output=Some(PathBuf::from(it.next().ok_or("--output requires a path")?)); }
        else if a=="--curl" { curl=it.next().ok_or("--curl requires a path")?; }
        else if a=="--ffmpeg" { ffmpeg=it.next().ok_or("--ffmpeg requires a path")?; }
        else if a=="--yt-dlp" { yt_dlp=it.next().ok_or("--yt-dlp requires a path")?; }
        else if a.to_string_lossy().starts_with('-') { return Err(format!("unknown option: {}",a.to_string_lossy())); }
        else if url.is_none() { url=Some(a.into_string().map_err(|_|"URL must be valid UTF-8")?); }
        else { return Err(format!("unexpected argument: {}",a.to_string_lossy())); }
    }
    let url=url.ok_or("a URL is required")?;
    if !url.starts_with("http://") && !url.starts_with("https://") { return Err("only http:// and https:// URLs are supported".into()); }
    Ok(Some(Args{url,output,curl,ffmpeg,yt_dlp}))
}
fn hls(url:&str)->bool { url.split(['?','#']).next().unwrap_or(url).to_ascii_lowercase().ends_with(".m3u8") }
fn default_name(url:&str,is_hls:bool)->String {
    let path=url.split(['?','#']).next().unwrap_or(url); let name=path.rsplit('/').next().unwrap_or("");
    let safe:String=name.chars().map(|c|if c.is_ascii_alphanumeric()||".-_".contains(c){c}else{'_'}).collect();
    if safe.is_empty()||safe=="."||safe==".." { if is_hls {"download.mp4"} else {"download.bin"}.into() }
    else if is_hls&&!safe.to_ascii_lowercase().ends_with(".mp4") {format!("{safe}.mp4")} else {safe}
}
fn is_direct(url:&str)->bool {
    let path=url.split(['?','#']).next().unwrap_or(url).to_ascii_lowercase();
    [".mp4",".m4v",".mov",".mkv",".webm",".mp3",".m4a",".aac",".wav",".flac",".ogg",".ts"].iter().any(|ext|path.ends_with(ext))
}
fn run(a:Args)->Result<(),String> {
    let is_hls=hls(&a.url); let direct=is_direct(&a.url);
    let output=a.output.unwrap_or_else(||if is_hls||direct {PathBuf::from(default_name(&a.url,is_hls))} else {PathBuf::from("download.%(ext)s")});
    if output.as_os_str().is_empty(){return Err("output path cannot be empty".into());}
    if !output.to_string_lossy().contains("%(ext)s") && output.exists(){return Err(format!("output already exists: {} (choose another path)",output.display()));}
    if let Some(parent)=output.parent().filter(|p|!p.as_os_str().is_empty()){std::fs::create_dir_all(parent).map_err(|e|format!("cannot create output directory: {e}"))?;}
    println!("Saving to: {}",output.display());
    let status=if is_hls {
        Command::new(&a.ffmpeg).args(["-hide_banner","-y","-i"]).arg(&a.url).args(["-c","copy","-bsf:a","aac_adtstoasc"]).arg(&output).status().map_err(|e|format!("could not start FFmpeg: {e}"))?
    }else if direct{
        Command::new(&a.curl).args(["--location","--fail","--show-error","--progress-bar","--output"]).arg(&output).arg("--").arg(&a.url).status().map_err(|e|format!("could not start curl: {e}"))?
    }else{
        Command::new(&a.yt_dlp).args(["--no-playlist","--no-overwrites","--output"]).arg(&output).arg("--").arg(&a.url).status().map_err(|e|format!("could not start yt-dlp: {e}; install yt-dlp or pass --yt-dlp <PATH>"))?
    };
    if status.success(){println!("Download complete: {}",output.display());Ok(())}
    else {if !output.to_string_lossy().contains("%(ext)s"){let _=std::fs::remove_file(&output);} Err(format!("downloader exited with {status}; incomplete output was removed when its path was explicit"))}
}
fn main()->ExitCode { match parse_args(){Ok(None)=>{usage();ExitCode::SUCCESS},Ok(Some(a))=>match run(a){Ok(())=>ExitCode::SUCCESS,Err(e)=>{eprintln!("error: {e}");ExitCode::FAILURE}},Err(e)=>{eprintln!("error: {e}\nTry --help for usage.");ExitCode::from(2)}}}
