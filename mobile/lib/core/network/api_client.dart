import 'dart:async';
import 'dart:io';
import 'dart:convert';

import 'package:flutter/foundation.dart';

import 'package:dio/dio.dart';

import '../../domain/models.dart';
import '../storage/session_store.dart';

class ApiFailure implements Exception {
  const ApiFailure(this.message, {this.code, this.statusCode});

  final String message;
  final String? code;
  final int? statusCode;

  @override
  String toString() => message;
}

class ApiClient {
  ApiClient(this._store, {Dio? dio, Dio? refreshDio})
    : _dio =
          dio ??
          Dio(
            BaseOptions(
              baseUrl: _baseUrl,
              connectTimeout: const Duration(seconds: 12),
              receiveTimeout: const Duration(seconds: 35),
              sendTimeout: const Duration(seconds: 35),
              contentType: Headers.jsonContentType,
            ),
          ),
      _refreshDio =
          refreshDio ??
          Dio(
            BaseOptions(
              baseUrl: _baseUrl,
              connectTimeout: const Duration(seconds: 12),
              receiveTimeout: const Duration(seconds: 20),
              contentType: Headers.jsonContentType,
            ),
          ) {
    _dio.interceptors.add(
      InterceptorsWrapper(
        onRequest: (options, handler) {
          final token = _store.accessToken;
          if (token != null && token.isNotEmpty) {
            options.headers['Authorization'] = 'Bearer $token';
          }
          handler.next(options);
        },
        onError: _handleError,
      ),
    );
  }

  static String get _baseUrl {
    const configured = String.fromEnvironment('API_BASE_URL');
    if (configured.isNotEmpty) {
      final cleaned = configured.replaceAll(RegExp(r'/+$'), '');
      if (Platform.isAndroid) {
        return cleaned
            .replaceFirst('localhost', '10.0.2.2')
            .replaceFirst('127.0.0.1', '10.0.2.2');
      }
      return cleaned;
    }
    if (kIsWeb) {
      return 'http://127.0.0.1:5000/api';
    }
    return Platform.isAndroid
        ? 'http://10.0.2.2:5000/api'
        : 'http://127.0.0.1:5000/api';
  }

  final SessionStore _store;
  final Dio _dio;
  final Dio _refreshDio;
  Future<String?>? _refreshing;

  String get sessionScope {
    try {
      final payload = jsonDecode(
        utf8.decode(
          base64Url.decode(
            base64Url.normalize(_store.accessToken!.split('.')[1]),
          ),
        ),
      );
      return '${payload['nameid'] ?? payload['sub'] ?? payload['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier']}';
    } catch (_) {
      return 'local-session';
    }
  }

  bool _isPublicAuth(String path) => const [
    '/auth/login',
    '/auth/register',
    '/auth/google',
    '/auth/refresh-token',
  ].any(path.contains);

  Future<void> _handleError(
    DioException error,
    ErrorInterceptorHandler handler,
  ) async {
    final request = error.requestOptions;
    final shouldRefresh =
        error.response?.statusCode == 401 &&
        request.extra['retried'] != true &&
        !_isPublicAuth(request.path) &&
        _store.refreshToken != null;
    if (!shouldRefresh) {
      handler.next(error);
      return;
    }

    try {
      final token = await _refreshAccessToken();
      if (token == null) {
        handler.next(error);
        return;
      }
      request.extra['retried'] = true;
      request.headers['Authorization'] = 'Bearer $token';
      final response = await _dio.fetch<dynamic>(request);
      handler.resolve(response);
    } on DioException catch (failure) {
      if (request.extra['retried'] == true &&
          failure.response?.statusCode == 401 &&
          request.headers['Authorization'] == 'Bearer ${_store.accessToken}') {
        await _store.clear();
      }
      handler.next(failure);
    } catch (failure) {
      handler.next(DioException(requestOptions: request, error: failure));
    }
  }

  Future<String?> _refreshAccessToken() async {
    final active = _refreshing;
    if (active != null) return active;
    final future = _performRefresh();
    _refreshing = future;
    try {
      return await future;
    } finally {
      if (identical(_refreshing, future)) _refreshing = null;
    }
  }

  Future<String?> uploadFile(
    String path, {
    required Uint8List? bytes,
    required String? fileName,
  }) async {
    if (bytes == null || fileName == null || fileName.isEmpty) return null;
    try {
      // Get authenticated user profile to obtain userId
      final profile = UserProfile.fromJson(await get('/auth/me'));
      final userId = profile.id;
      if (userId.isEmpty) return null;

      final storageUrl = supabaseStorageUrl;
      final anonKey = supabaseAnonKey;

      // Build Supabase Storage upload URL (bucket: receipts)
      final bucket = 'receipts';
      final filePath = '$userId/$fileName';
      final uploadUrl =
          '$storageUrl/storage/v1/object/uploads?bucket=$bucket&name=${Uri.encodeComponent(filePath)}&access_token=$anonKey';

      // Create the upload request (Supabase uses signed upload URLs for direct upload)
      final client = Dio();
      client.options.headers['Authorization'] = 'Bearer $anonKey';
      client.options.headers['apikey'] = anonKey;
      client.options.headers['Content-Type'] = 'application/octet-stream';

      final response = await client.post(uploadUrl, data: bytes);

      if (response.statusCode != 200) return null;

      // Extract the location from the response to construct the public URL
      final location = response.data['location'] as String?;
      if (location == null) return null;

      return '$storageUrl/storage/v1/object/public/$bucket/$filePath';
    } on Exception {
      return null;
    }
  }

  Future<String> uploadMediaDataUrl(
    String dataUrl, {
    String folder = 'records',
  }) async {
    if (!dataUrl.startsWith('data:')) {
      return dataUrl;
    }
    final res = await post(
      '/media/upload-dataurl',
      data: {'dataUrl': dataUrl, 'folder': folder},
    );
    final url = (res is Map ? res['url']?.toString() : null) ?? '';
    if (url.isEmpty) {
      throw const ApiFailure('Could not upload the selected image.');
    }
    return url;
  }

  static Map<String, String>? mediaAuthHeaders(
    String? accessToken,
    String resolvedUrl,
  ) {
    if (accessToken == null || accessToken.isEmpty) return null;
    if (!resolvedUrl.contains('/api/media/files/')) return null;
    return {'Authorization': 'Bearer $accessToken'};
  }

  static String resolveMediaUrl(String value) {
    final trimmed = value.trim();
    if (trimmed.startsWith('http://') ||
        trimmed.startsWith('https://') ||
        trimmed.startsWith('data:')) {
      return trimmed;
    }
    if (trimmed.startsWith('/')) {
      final base = Uri.tryParse(_baseUrl);
      if (base != null && base.hasScheme && base.host.isNotEmpty) {
        return base
            .replace(path: trimmed, query: null, fragment: null)
            .toString();
      }
    }
    return trimmed;
  }

  Future<String?> _performRefresh() async {
    final refresh = _store.refreshToken;
    if (refresh == null) return null;
    final Response<dynamic> response;
    try {
      response = await _refreshDio.post<dynamic>(
        '/auth/refresh-token',
        data: {'refreshToken': refresh},
      );
    } on DioException catch (failure) {
      if ((failure.response?.statusCode == 401 ||
              failure.response?.statusCode == 403) &&
          _store.refreshToken == refresh) {
        await _store.clear();
      }
      rethrow;
    }
    final body = _unwrap(response.data);
    final access = body['accessToken']?.toString();
    final rotated = body['refreshToken']?.toString();
    if (access == null || rotated == null) {
      throw const ApiFailure(
        'Tenvora returned an incomplete session. Try again.',
      );
    }
    // A late response must not restore credentials after local sign-out.
    if (_store.refreshToken != refresh) return null;
    await _store.save(access: access, refresh: rotated);
    return access;
  }

  Future<dynamic> get(String path, {Map<String, dynamic>? query}) async {
    try {
      return _unwrap(
        (await _dio.get<dynamic>(path, queryParameters: query)).data,
      );
    } on DioException catch (error) {
      throw _failure(error);
    }
  }

  Future<dynamic> post(
    String path, {
    Object? data,
    Map<String, dynamic>? headers,
  }) async {
    try {
      return _unwrap(
        (await _dio.post<dynamic>(
          path,
          data: data,
          options: Options(headers: headers),
        )).data,
      );
    } on DioException catch (error) {
      throw _failure(error);
    }
  }

  Future<dynamic> put(String path, {Object? data}) async {
    try {
      return _unwrap((await _dio.put<dynamic>(path, data: data)).data);
    } on DioException catch (error) {
      throw _failure(error);
    }
  }

  Future<dynamic> patch(String path, {Object? data}) async {
    try {
      return _unwrap((await _dio.patch<dynamic>(path, data: data)).data);
    } on DioException catch (error) {
      throw _failure(error);
    }
  }

  Future<dynamic> delete(String path) async {
    try {
      return _unwrap((await _dio.delete<dynamic>(path)).data);
    } on DioException catch (error) {
      throw _failure(error);
    }
  }

  static const String supabaseStorageUrl = String.fromEnvironment(
    'SUPABASE_STORAGE_URL',
    defaultValue: 'https://xxxxxx.supabase.co',
  );
  static const String supabaseAnonKey = String.fromEnvironment(
    'SUPABASE_ANON_KEY',
    defaultValue: 'eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.xxxxx',
  );

  static Map<String, dynamic> _unwrap(dynamic value) {
    if (value is! Map) return {'value': value};
    final body = Map<String, dynamic>.from(value);
    if (body['success'] == false) {
      throw ApiFailure(
        body['message']?.toString() ?? 'Request failed.',
        code: body['code']?.toString(),
      );
    }
    final data = body.containsKey('data') ? body['data'] : body;
    if (data is Map) return Map<String, dynamic>.from(data);
    return {'value': data};
  }

  static ApiFailure _failure(DioException error) {
    final raw = error.response?.data;
    if (raw is Map) {
      final body = Map<String, dynamic>.from(raw);
      final errors = body['errors'];
      final message =
          body['message']?.toString() ??
          (errors is List && errors.isNotEmpty
              ? errors.first.toString()
              : null);
      if (message != null && message.isNotEmpty) {
        return ApiFailure(
          message,
          code: body['code']?.toString(),
          statusCode: error.response?.statusCode,
        );
      }
    }
    return ApiFailure(
      error.type == DioExceptionType.connectionError || error.response == null
          ? 'Could not reach Tenvora. Check your connection and try again.'
          : 'Tenvora could not complete this request.',
      statusCode: error.response?.statusCode,
    );
  }
}
