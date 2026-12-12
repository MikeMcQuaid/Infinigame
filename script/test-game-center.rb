# Exercise registration and retries without an App Store Connect account.
load File.expand_path('game-center', __dir__)

# Capture the byte ranges sent to Apple's separate upload host, including on retries.
upload = Object.new
parts = []
upload.define_singleton_method(:request) do |req|
  raise 'Wrong artwork upload request' unless req.method == 'PUT' && req.path == '/art' && req['Upload-Test'] == 'signed'
  parts << req.body
  Net::HTTPOK.new('1.1', '200', 'OK')
end
Net::HTTP.define_singleton_method(:start) do |host, port, use_ssl:, &block|
  raise 'Unexpected network destination' unless host == 'upload.example.invalid' && port == 443 && use_ssl
  block.call(upload)
end

class GameCenterFixture < GameCenter
  attr_reader :writes
  attr_accessor :fail_upload, :deny_read

  def initialize(entry, game_center_enabled: true)
    @entry = entry
    @app = { 'id' => 'app' }
    @records = {}
    @records['detail'] = { 'type' => 'gameCenterDetails', 'id' => 'detail' } if game_center_enabled
    @writes = []
  end

  def list(path, _query = {})
    raise "Forbidden: #{path}" if deny_read == path
    raise 'Game Center must be enabled before listing its records' unless @records['detail']
    case path
    when '/v1/gameCenterDetails/detail/gameCenterAppVersions' then [{ 'attributes' => { 'enabled' => true } }]
    when '/v1/gameCenterDetails/detail/gameCenterAchievementsV2' then [@records['achievement']].compact
    when '/v2/gameCenterAchievements/achievement/versions'
      [{ 'type' => 'gameCenterAchievementVersions', 'id' => 'first', 'attributes' => { 'version' => 1, 'state' => 'PREPARE_FOR_SUBMISSION' } }]
    when '/v2/gameCenterAchievementVersions/first/localizations' then [@records['localisation']].compact
    else raise path
    end
  end

  def request(method, path, body = nil)
    raise "Forbidden: #{path}" if method == 'GET' && deny_read == path
    @writes << [method, path] if method != 'GET'
    data = body && JSON.parse(JSON.generate(body)).fetch('data')
    record = case [method, path]
    when ['GET', '/v1/apps/app/gameCenterDetail'] then @records['detail']
    when ['POST', '/v1/gameCenterDetails']
      raise 'Game Center already enabled' if @records['detail']
      raise 'Expected to enable Game Center for the selected app' unless data == {
        'type' => 'gameCenterDetails', 'relationships' => { 'app' => { 'data' => { 'type' => 'apps', 'id' => 'app' } } }
      }
      @records['detail'] = { 'type' => 'gameCenterDetails', 'id' => 'detail' }
    when ['POST', '/v2/gameCenterAchievements']
      raise 'Wrong Game Center detail' unless data.dig('relationships', 'gameCenterDetail', 'data') == @records.fetch('detail')
      raise 'Missing inline version' unless body[:included] == body.dig(:data, :relationships, :versions, :data)
      raise 'Wrong achievement' unless data.fetch('attributes') == {
        'vendorIdentifier' => @entry[:apple_id], 'referenceName' => @entry[:title], 'points' => @entry[:points],
        'showBeforeEarned' => !@entry[:hidden], 'repeatable' => false
      }
      @records['achievement'] = data.merge('id' => 'achievement')
    when ['POST', '/v2/gameCenterAchievementLocalizations']
      raise 'Wrong version' unless data.dig('relationships', 'version', 'data', 'id') == 'first'
      raise 'Wrong localisation text' unless data.fetch('attributes') == {
        'locale' => 'en-GB', 'name' => @entry[:title], 'beforeEarnedDescription' => @entry[:hint],
        'afterEarnedDescription' => @entry[:description]
      }
      @records['localisation'] = data.merge('id' => 'localisation')
    when ['POST', '/v2/gameCenterAchievementImages']
      raise 'Wrong localisation' unless data.dig('relationships', 'localization', 'data', 'id') == 'localisation'
      @records['localisation']['relationships']['image'] = { 'data' => { 'id' => 'art' } }
      attrs = data.fetch('attributes')
      raise 'Wrong image' unless attrs == { 'fileName' => File.basename(@entry[:image]), 'fileSize' => File.size(@entry[:image]) }
      size = attrs.fetch('fileSize')
      parts = [[0, size / 2], [size / 2, size - size / 2]].map do |offset, length|
        { 'offset' => offset, 'length' => length, 'method' => 'PUT', 'url' => 'https://upload.example.invalid/art',
          'requestHeaders' => [{ 'name' => 'Upload-Test', 'value' => 'signed' }] }
      end
      @records['art'] = { 'id' => 'art', 'attributes' => attrs.merge('assetDeliveryState' => { 'state' => 'AWAITING_UPLOAD' }, 'uploadOperations' => parts) }
    when ['GET', '/v2/gameCenterAchievementLocalizations/localisation/image'] then @records.fetch('art')
    when ['PATCH', '/v2/gameCenterAchievementImages/art']
      raise IOError, 'Interrupted upload' if fail_upload
      raise 'Image was not committed' unless data.dig('attributes', 'uploaded')
      @records['art']['attributes']['assetDeliveryState']['state'] = 'COMPLETE'
      @records['art']
    else raise "#{method} #{path}"
    end
    { 'data' => record }
  end
end

rows = GameCenter.catalogue
rows.each do |row|
  account = GameCenterFixture.new(row)
  parts.clear
  account.register([row], apply: true)
  raise 'Uploaded bytes differ from the artwork' unless parts.size == 2 && parts.join == File.binread(row[:image])
  raise 'Expected creation of the achievement, wording and image followed by its commit' unless account.writes.map(&:first) == %w[POST POST POST PATCH]
end

entry = rows.first
fresh = GameCenterFixture.new(entry, game_center_enabled: false)
fresh.register([entry], apply: false)
abort 'Previewing first-time setup must not write' unless fresh.writes.empty?
fresh.deny_read = '/v1/apps/app/gameCenterDetail'
begin
  fresh.register([entry], apply: true)
  abort 'Registration must stop if the key cannot read the Game Center detail'
rescue RuntimeError => error
  raise unless error.message.start_with?('Forbidden:')
end
abort 'Denied access must not trigger first-time setup' unless fresh.writes.empty?
fresh.deny_read = nil
fresh.register([entry], apply: true)
abort 'First registration must enable Game Center before creating the achievement' unless fresh.writes.map(&:last) == %w[
  /v1/gameCenterDetails /v2/gameCenterAchievements /v2/gameCenterAchievementLocalizations
  /v2/gameCenterAchievementImages /v2/gameCenterAchievementImages/art
]
fresh.writes.clear
fresh.register([entry], apply: true)
abort 'Retrying first-time setup must reuse the detail and achievement' unless fresh.writes.empty?

apple = GameCenterFixture.new(entry)
apple.register([entry], apply: false)
abort 'Checking a missing achievement must not write' unless apple.writes.empty?
apple.fail_upload = true
begin
  apple.register([entry], apply: true)
  abort 'Expected a recoverable upload failure'
rescue IOError
  apple.fail_upload = false
end
apple.writes.clear
parts.clear
apple.register([entry], apply: false)
abort 'Checking an existing achievement must not write' unless apple.writes.empty? && parts.empty?
apple.register([entry], apply: true)
abort 'Retry should reuse the draft and image' unless apple.writes == [['PATCH', '/v2/gameCenterAchievementImages/art']]
apple.writes.clear
parts.clear
apple.register([entry], apply: false)
abort 'Checking an existing achievement must not write' unless apple.writes.empty? && parts.empty?
apple.register([entry], apply: true)
abort 'Registration should be idempotent' unless apple.writes.empty?
begin
  apple.register([entry.merge(description: 'Wrong text')], apply: false)
  abort 'Checking must compare the remote localisation'
rescue RuntimeError => error
  raise unless error.message.include?('wording differs')
end
uncropped = entry.merge(image: 'ArtSource/Achievements/daylight.jpg')
begin
  apple.register([uncropped], apply: false)
  abort 'Checking must detect a change in artwork size even when the name matches'
rescue RuntimeError => error
  raise unless error.message.include?('artwork name or size differs')
end
apple.deny_read = '/v2/gameCenterAchievementVersions/first/localizations'
begin
  apple.register([entry], apply: false)
  abort 'Checking must fail if the key cannot read the localisation'
rescue RuntimeError => error
  raise unless error.message.start_with?('Forbidden:')
end
abort 'Validation errors must not write' unless apple.writes.empty?
begin
  GameCenter.validate([entry, entry])
  abort 'Duplicate identifiers should fail before reaching Apple'
rescue RuntimeError => error
  raise unless error.message.include?('Duplicate apple_id')
end
begin
  GameCenter.validate([uncropped])
  abort 'Uncropped artwork should fail'
rescue RuntimeError => error
  raise unless error.message.include?('1024')
end
puts "Game Center registration tests passed for all #{rows.size} achievements"
