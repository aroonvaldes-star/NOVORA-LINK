//! Portable NOVORA `FILES v2` (`NLF2`) wire protocol implementation.
//! Byte-for-byte compatible with `src/LINUX/Files/NLControlFileProtocolV2.cs`
//! and `src/ANDROID/AndroidService/NLAndroidServiceFilesV2.cs`.

use serde::{Deserialize, Serialize};
use tokio::io::{AsyncReadExt, AsyncWriteExt};

#[allow(dead_code)]
pub const FILES_V2_VERSION: u32 = 2;
#[allow(dead_code)]
pub const FILES_V2_HEADER_BYTES: usize = 36;
#[allow(dead_code)]
pub const FILES_V2_CHUNK_BYTES: usize = 65_536;
#[allow(dead_code)]
pub const FILES_V2_INITIAL_WINDOW_BYTES: u32 = 262_144;
#[allow(dead_code)]
pub const FILES_V2_MAX_WINDOW_BYTES: u32 = 1_048_576;
#[allow(dead_code)]
pub const FILES_V2_MAX_METADATA_BYTES: usize = 8_192;
#[allow(dead_code)]
pub const FILES_V2_MAX_ERROR_BYTES: usize = 1_024;
#[allow(dead_code)]
pub const FILES_V2_MAX_FILE_BYTES: u64 = 2 * 1024 * 1024 * 1024;

#[repr(u8)]
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
#[allow(dead_code)]
pub enum FileFrameKindV2 {
    Begin = 1,
    Data = 2,
    Ack = 3,
    Commit = 4,
    Cancel = 5,
    Error = 6,
    Complete = 7,
    Cancelled = 8,
}

impl FileFrameKindV2 {
    #[allow(dead_code)]
    pub fn from_u8(v: u8) -> Option<Self> {
        match v {
            1 => Some(Self::Begin),
            2 => Some(Self::Data),
            3 => Some(Self::Ack),
            4 => Some(Self::Commit),
            5 => Some(Self::Cancel),
            6 => Some(Self::Error),
            7 => Some(Self::Complete),
            8 => Some(Self::Cancelled),
            _ => None,
        }
    }
}

#[derive(Debug, Clone, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
#[allow(dead_code)]
pub struct FileMetadataV2 {
    pub name: String,
    pub length: u64,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub relative_path: Option<String>,
}

impl FileMetadataV2 {
    #[allow(dead_code)]
    pub fn validate(&self) -> Result<(), String> {
        if self.length > FILES_V2_MAX_FILE_BYTES {
            return Err("The maximum file length is 2 GiB.".to_string());
        }
        validate_novora_segment(&self.name)?;
        if let Some(path) = self.relative_path.as_deref() {
            if !path.is_empty() {
                if path.len() > 2048 || path.starts_with('/') || path.starts_with('\\') {
                    return Err("Invalid relative directory.".to_string());
                }
                let normalized = path.replace('\\', "/");
                for seg in normalized.split('/') {
                    validate_novora_segment(seg)?;
                }
            }
        }
        Ok(())
    }

    #[allow(dead_code)]
    pub fn encode(&self) -> Result<Vec<u8>, String> {
        self.validate()?;
        let bytes = serde_json::to_vec(self).map_err(|e| format!("Invalid FILES metadata: {}", e))?;
        if bytes.len() > FILES_V2_MAX_METADATA_BYTES {
            return Err("FILES metadata exceeds 8192 bytes.".to_string());
        }
        Ok(bytes)
    }

    #[allow(dead_code)]
    pub fn decode(bytes: &[u8]) -> Result<Self, String> {
        if bytes.is_empty() || bytes.len() > FILES_V2_MAX_METADATA_BYTES {
            return Err("Invalid FILES metadata size.".to_string());
        }
        // Strict UTF-8 check prevents invalid byte sequences from becoming replacement chars.
        let s = std::str::from_utf8(bytes).map_err(|_| "Invalid FILES metadata UTF-8.".to_string())?;
        let meta: Self =
            serde_json::from_str(s).map_err(|e| format!("Invalid FILES metadata JSON: {}", e))?;
        meta.validate()?;
        Ok(meta)
    }
}

/// Validates a single file name or relative directory segment matching `NLControlFileProtocolV2.ValidateSegment`.
#[allow(dead_code)]
pub fn validate_novora_segment(value: &str) -> Result<(), String> {
    if value.trim().is_empty()
        || value.len() > 255
        || value == "."
        || value == ".."
        || value.ends_with('.')
        || value.ends_with(' ')
    {
        return Err("Invalid file name or directory segment.".to_string());
    }
    if value.chars().any(|c| {
        c.is_control()
            || matches!(
                c,
                '/' | '\\' | ':' | '*' | '?' | '"' | '<' | '>' | '|'
            )
    }) {
        return Err("Invalid file name or directory segment.".to_string());
    }
    Ok(())
}

/// Matches `NLControlFileProtocolV2.ValidatePayloadSize` exactly.
#[allow(dead_code)]
pub fn validate_payload_size(kind: FileFrameKindV2, bytes: u32) -> Result<(), String> {
    let valid = match kind {
        FileFrameKindV2::Begin => bytes > 0 && bytes <= FILES_V2_MAX_METADATA_BYTES as u32,
        FileFrameKindV2::Data => bytes > 0 && bytes <= FILES_V2_CHUNK_BYTES as u32,
        FileFrameKindV2::Ack => bytes == 4,
        FileFrameKindV2::Commit | FileFrameKindV2::Complete => bytes == 32,
        FileFrameKindV2::Cancel | FileFrameKindV2::Cancelled => bytes == 0,
        FileFrameKindV2::Error => bytes <= FILES_V2_MAX_ERROR_BYTES as u32,
    };
    if valid {
        Ok(())
    } else {
        Err("Invalid FILES frame kind or payload length.".to_string())
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
#[allow(dead_code)]
pub struct FileFrameHeaderV2 {
    pub kind: FileFrameKindV2,
    pub transfer_id: [u8; 16],
    pub offset: u64,
    pub payload_len: u32,
}

impl FileFrameHeaderV2 {
    #[allow(dead_code)]
    pub fn encode(&self) -> Result<[u8; FILES_V2_HEADER_BYTES], String> {
        if self.transfer_id == [0u8; 16] {
            return Err("Empty FILES transfer id.".to_string());
        }
        if self.offset > FILES_V2_MAX_FILE_BYTES {
            return Err("Invalid FILES offset.".to_string());
        }
        validate_payload_size(self.kind, self.payload_len)?;
        let mut h = [0u8; FILES_V2_HEADER_BYTES];
        h[0..4].copy_from_slice(b"NLF2");
        h[4] = self.kind as u8;
        h[5] = 0;
        h[6..8].copy_from_slice(&(FILES_V2_HEADER_BYTES as u16).to_be_bytes());
        h[8..12].copy_from_slice(&self.payload_len.to_be_bytes());
        h[12..28].copy_from_slice(&self.transfer_id);
        h[28..36].copy_from_slice(&self.offset.to_be_bytes());
        Ok(h)
    }

    #[allow(dead_code)]
    pub fn decode(h: &[u8; FILES_V2_HEADER_BYTES]) -> Result<Self, String> {
        if &h[0..4] != b"NLF2"
            || h[5] != 0
            || u16::from_be_bytes([h[6], h[7]]) as usize != FILES_V2_HEADER_BYTES
        {
            return Err("Invalid FILES v2 header.".to_string());
        }
        let kind = FileFrameKindV2::from_u8(h[4])
            .ok_or_else(|| "Unknown FILES v2 frame kind.".to_string())?;
        let payload_len = u32::from_be_bytes([h[8], h[9], h[10], h[11]]);
        // Validate payload size BEFORE allocation.
        validate_payload_size(kind, payload_len)?;
        let mut transfer_id = [0u8; 16];
        transfer_id.copy_from_slice(&h[12..28]);
        if transfer_id == [0u8; 16] {
            return Err("Empty FILES transfer id.".to_string());
        }
        let offset = u64::from_be_bytes([h[28], h[29], h[30], h[31], h[32], h[33], h[34], h[35]]);
        if offset > FILES_V2_MAX_FILE_BYTES {
            return Err("Invalid FILES offset.".to_string());
        }
        Ok(Self {
            kind,
            transfer_id,
            offset,
            payload_len,
        })
    }
}

#[derive(Debug, Clone, PartialEq, Eq)]
#[allow(dead_code)]
pub struct FileFrameV2 {
    pub kind: FileFrameKindV2,
    pub transfer_id: [u8; 16],
    pub offset: u64,
    pub payload: Vec<u8>,
}

impl FileFrameV2 {
    #[allow(dead_code)]
    pub fn begin(transfer_id: [u8; 16], metadata: &FileMetadataV2) -> Result<Self, String> {
        Ok(Self {
            kind: FileFrameKindV2::Begin,
            transfer_id,
            offset: 0,
            payload: metadata.encode()?,
        })
    }

    #[allow(dead_code)]
    pub fn ack(transfer_id: [u8; 16], offset: u64, credit: u32) -> Result<Self, String> {
        if credit > FILES_V2_MAX_WINDOW_BYTES {
            return Err("Invalid FILES credit.".to_string());
        }
        Ok(Self {
            kind: FileFrameKindV2::Ack,
            transfer_id,
            offset,
            payload: credit.to_be_bytes().to_vec(),
        })
    }

    #[allow(dead_code)]
    pub fn read_credit(&self) -> Result<u32, String> {
        if self.kind != FileFrameKindV2::Ack || self.payload.len() != 4 {
            return Err("Invalid FILES acknowledgement.".to_string());
        }
        let credit = u32::from_be_bytes([
            self.payload[0],
            self.payload[1],
            self.payload[2],
            self.payload[3],
        ]);
        if credit > FILES_V2_MAX_WINDOW_BYTES {
            return Err("Excessive FILES credit.".to_string());
        }
        Ok(credit)
    }

    #[allow(dead_code)]
    pub fn commit(transfer_id: [u8; 16], offset: u64, sha256: [u8; 32]) -> Self {
        Self {
            kind: FileFrameKindV2::Commit,
            transfer_id,
            offset,
            payload: sha256.to_vec(),
        }
    }

    #[allow(dead_code)]
    pub fn complete(transfer_id: [u8; 16], offset: u64, sha256: [u8; 32]) -> Self {
        Self {
            kind: FileFrameKindV2::Complete,
            transfer_id,
            offset,
            payload: sha256.to_vec(),
        }
    }

    #[allow(dead_code)]
    pub fn error(transfer_id: [u8; 16], offset: u64, diagnostic: &str) -> Self {
        let mut bytes = diagnostic.as_bytes().to_vec();
        if bytes.len() > FILES_V2_MAX_ERROR_BYTES {
            bytes = b"FILES storage or transfer failed.".to_vec();
        }
        Self {
            kind: FileFrameKindV2::Error,
            transfer_id,
            offset,
            payload: bytes,
        }
    }

    #[allow(dead_code)]
    pub fn read_error(&self) -> Result<&str, String> {
        std::str::from_utf8(&self.payload).map_err(|_| "Invalid error UTF-8.".to_string())
    }

    #[allow(dead_code)]
    pub fn validate(&self) -> Result<(), String> {
        let header = FileFrameHeaderV2 {
            kind: self.kind,
            transfer_id: self.transfer_id,
            offset: self.offset,
            payload_len: u32::try_from(self.payload.len())
                .map_err(|_| "FILES payload overflow.".to_string())?,
        };
        let _ = header.encode()?;
        match self.kind {
            FileFrameKindV2::Begin => {
                if self.offset != 0 {
                    return Err("Begin must have offset zero.".to_string());
                }
                let _ = FileMetadataV2::decode(&self.payload)?;
            }
            FileFrameKindV2::Ack => {
                let _ = self.read_credit()?;
            }
            FileFrameKindV2::Error => {
                let _ = self.read_error()?;
            }
            _ => {}
        }
        Ok(())
    }
}

/// Writes a validated `NLF2` frame (36-byte big-endian header + payload) and flushes the stream.
#[allow(dead_code)]
pub async fn write_frame_v2<W: AsyncWriteExt + Unpin>(
    writer: &mut W,
    frame: &FileFrameV2,
) -> Result<(), String> {
    frame.validate()?;
    let header = FileFrameHeaderV2 {
        kind: frame.kind,
        transfer_id: frame.transfer_id,
        offset: frame.offset,
        payload_len: frame.payload.len() as u32,
    }
    .encode()?;
    writer.write_all(&header).await.map_err(|e| e.to_string())?;
    if !frame.payload.is_empty() {
        writer
            .write_all(&frame.payload)
            .await
            .map_err(|e| e.to_string())?;
    }
    writer.flush().await.map_err(|e| e.to_string())
}

/// Reads an `NLF2` frame. Returns `Ok(None)` only on clean EOF before the first header byte.
#[allow(dead_code)]
pub async fn read_frame_v2<R: AsyncReadExt + Unpin>(
    reader: &mut R,
) -> Result<Option<FileFrameV2>, String> {
    let mut header = [0u8; FILES_V2_HEADER_BYTES];
    let n = reader
        .read(&mut header[..1])
        .await
        .map_err(|e| e.to_string())?;
    if n == 0 {
        return Ok(None);
    }
    reader
        .read_exact(&mut header[1..])
        .await
        .map_err(|e| e.to_string())?;
    let parsed = FileFrameHeaderV2::decode(&header)?;
    let mut payload = vec![0u8; parsed.payload_len as usize];
    if !payload.is_empty() {
        reader
            .read_exact(&mut payload)
            .await
            .map_err(|e| e.to_string())?;
    }
    let frame = FileFrameV2 {
        kind: parsed.kind,
        transfer_id: parsed.transfer_id,
        offset: parsed.offset,
        payload,
    };
    frame.validate()?;
    Ok(Some(frame))
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn validates_metadata_and_segments() {
        let meta = FileMetadataV2 {
            name: "novora.apk".to_string(),
            length: 4_096,
            relative_path: Some("Apps/Android".to_string()),
        };
        let encoded = meta.encode().unwrap();
        let decoded = FileMetadataV2::decode(&encoded).unwrap();
        assert_eq!(decoded, meta);

        assert!(validate_novora_segment("..").is_err());
        assert!(validate_novora_segment("bad/name").is_err());
        assert!(validate_novora_segment("trailing.").is_err());
        assert!(validate_payload_size(FileFrameKindV2::Ack, 4).is_ok());
        assert!(validate_payload_size(FileFrameKindV2::Ack, 5).is_err());
        assert!(validate_payload_size(FileFrameKindV2::Commit, 32).is_ok());
        assert!(validate_payload_size(FileFrameKindV2::Cancel, 0).is_ok());
        assert!(validate_payload_size(FileFrameKindV2::Cancel, 1).is_err());
    }

    #[tokio::test]
    async fn async_duplex_roundtrips_begin_ack_commit_complete() {
        let (mut tx, mut rx) = tokio::io::duplex(4096);
        let id = [0x42u8; 16];
        let digest = [0xABu8; 32];
        let meta = FileMetadataV2 {
            name: "clip.mkv".to_string(),
            length: 128,
            relative_path: Some("Videos".to_string()),
        };

        let begin = FileFrameV2::begin(id, &meta).unwrap();
        let ack = FileFrameV2::ack(id, 128, FILES_V2_INITIAL_WINDOW_BYTES).unwrap();
        let commit = FileFrameV2::commit(id, 128, digest);
        let complete = FileFrameV2::complete(id, 128, digest);

        write_frame_v2(&mut tx, &begin).await.unwrap();
        write_frame_v2(&mut tx, &ack).await.unwrap();
        write_frame_v2(&mut tx, &commit).await.unwrap();
        write_frame_v2(&mut tx, &complete).await.unwrap();
        drop(tx);

        let r_begin = read_frame_v2(&mut rx).await.unwrap().unwrap();
        assert_eq!(r_begin.kind, FileFrameKindV2::Begin);
        assert_eq!(FileMetadataV2::decode(&r_begin.payload).unwrap(), meta);

        let r_ack = read_frame_v2(&mut rx).await.unwrap().unwrap();
        assert_eq!(r_ack.read_credit().unwrap(), FILES_V2_INITIAL_WINDOW_BYTES);

        let r_commit = read_frame_v2(&mut rx).await.unwrap().unwrap();
        assert_eq!(r_commit.kind, FileFrameKindV2::Commit);
        assert_eq!(r_commit.payload, digest);

        let r_complete = read_frame_v2(&mut rx).await.unwrap().unwrap();
        assert_eq!(r_complete.kind, FileFrameKindV2::Complete);
        assert_eq!(r_complete.payload, digest);

        assert!(read_frame_v2(&mut rx).await.unwrap().is_none());
    }
}
