# frozen_string_literal: true

require 'open3'

# Finds the files that hold a secret, so a run that types one can show it left no copy behind. It
# reads every file under the roots changed since a time, and looks inside zstd and gzip data too:
# an .xcresult keeps its activities zstd-compressed and Xcode gzips its logs, and a plain grep reads
# nothing in either. It returns paths only, never what it matched.
module SecretScan
  ZSTD = "\x28\xB5\x2F\xFD".b
  GZIP = "\x1F\x8B".b

  module_function

  # Files are read this much at a time, so a screen recording of a gigabyte or more is read like any other.
  CHUNK_BYTES = 64 * 1024 * 1024

  Result = Struct.new(:hits, :read)

  # Scans files under roots modified at or after since. hits are the paths whose bytes (decompressed
  # where they're zstd or gzip) contain secret as UTF-8 or UTF-16.
  def scan(secret, roots, since:, chunk_bytes: CHUNK_BYTES)
    needles = forms(secret)
    paths = files(roots, since).map(&:first)
    Result.new(paths.select { |path| holds?(path, needles, chunk_bytes) }, paths.size)
  end

  # XCTest cuts the text in a "Type '…'" activity title to about 20 characters, so a typed secret
  # longer than that is only there in part: the first 12 characters are searched for too.
  PREFIX = 12

  def forms(secret)
    text = secret.dup.force_encoding(Encoding::UTF_8)
    return [secret.b] unless text.valid_encoding?

    [text, text[0, PREFIX]].flat_map { |t| [t.b, t.encode('UTF-16LE').b, t.encode('UTF-16BE').b] }.uniq
  end

  # [path, size] of regular files under roots changed since since. Directories it can't list are passed over: the
  # user temp dir has some that macOS keeps from every process.
  def files(roots, since)
    found = []
    pending = roots.select { |root| File.directory?(root) }
    until pending.empty?
      dir = pending.pop
      children = begin
        Dir.children(dir)
      rescue SystemCallError
        next
      end
      children.each do |name|
        path = File.join(dir, name)
        stat = File.lstat(path)
        if stat.directory?
          pending << path
        elsif stat.file? && stat.mtime >= since
          found << [path, stat.size]
        end
      rescue SystemCallError
        next
      end
    end
    found
  end

  # The raw bytes are always read; zstd or gzip data is then read decompressed as well. A file that
  # only looks compressed (a decompressor that fails or stops early) has still had its raw bytes read.
  def holds?(path, needles, chunk_bytes)
    head = File.open(path, 'rb') { |f| f.read(4) }.to_s.b
    return true if File.open(path, 'rb') { |f| stream_includes?(f, needles, chunk_bytes) }

    tool = if head == ZSTD
             %w[zstd -dcq]
           elsif head.byteslice(0, 2) == GZIP
             %w[gzip -dc]
           end
    return false unless tool

    IO.popen([*tool, path], 'rb', err: File::NULL) { |io| stream_includes?(io, needles, chunk_bytes) }
  rescue SystemCallError
    false
  end

  # Reads io a chunk at a time. Each chunk is searched with the end of the one before it, one byte
  # short of the longest needle, so a needle split across two chunks is still found.
  def stream_includes?(io, needles, chunk_bytes)
    keep = needles.map(&:bytesize).max - 1
    tail = ''.b
    while (chunk = io.read(chunk_bytes))
      window = tail + chunk.b
      return true if needles.any? { |needle| window.include?(needle) }

      tail = window.byteslice([window.bytesize - keep, 0].max, keep) || ''.b
    end
    false
  end
end
